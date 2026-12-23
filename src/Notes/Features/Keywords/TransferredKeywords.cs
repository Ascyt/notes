using Notes.Features.Bridges;
using Notes.Features.Components.Transfer;
using Notes.Features.Configuration;

namespace Notes.Features.Keywords;

/// <summary>
/// Keeps the keywords right when entries are moved or copied (docs/administration/keywords.md, Copying, moving, archiving): those of what is
/// moved go along. A copy has none, which the <see cref="TransferExecutor"/> sees to before it is put in place, so that no keyword is ever
/// there twice.
/// </summary>
public sealed class TransferredKeywords(FolderConfigStore configs, EntryLocations locations, ILogger<TransferredKeywords> logger)
{
    /// <summary>The keywords of a moved entry, with where it goes: the file in the directory, or the directory itself.</summary>
    internal sealed record Moved(string Directory, string? File, string Keywords)
    {
        public string Path => File is null ? Directory : System.IO.Path.Combine(Directory, File);
    }

    /// <summary>What is known before the transfer, which takes the entries away from where they were.</summary>
    public sealed class Before
    {
        internal List<Moved> Entries { get; } = [];

        /// <summary>The directories (where they go) that other <c>keywordDefault</c>s may reach than before.</summary>
        internal List<string> ReachedByOthers { get; } = [];
    }

    public Before Find(TransferKind kind, string physicalTarget, IEnumerable<TransferItem> items)
    {
        Before before = new();
        if (kind == TransferKind.Delete)
            return before;

        bool isTargetReached = configs.Get(physicalTarget).Config?.Keywords.Default is { Recursive: true }
            || configs.IsBelowRecursiveKeywordDefault(physicalTarget);
        foreach (TransferItem item in items)
        {
            string destination = Path.Combine(physicalTarget, item.Name);
            // (A copy's lists were emptied, also where there should be none)
            if (item.IsDirectory && (kind == TransferKind.Copy || configs.IsBelowRecursiveKeywordDefault(item.Source) != isTargetReached))
                before.ReachedByOthers.Add(destination);
            if (kind == TransferKind.Copy)
                continue;

            Add(item.Source, destination, item.IsDirectory);
            // (Those inside it are in the configurations in it, which stay behind where the user may not manage them)
            foreach (InsideEntry inside in item.Contents)
                Add(inside.Path, Path.Combine(destination, inside.RelativePath), inside.IsDirectory);
        }
        return before;

        void Add(string source, string destination, bool isDirectory)
        {
            string? keywords = isDirectory ? configs.KeywordsToCarry(source, null)
                : configs.KeywordsToCarry(locations.ParentOf(source)!, Path.GetFileName(source));
            if (keywords is not null)
                before.Entries.Add(isDirectory ? new Moved(destination, null, keywords)
                    : new Moved(Path.GetDirectoryName(destination)!, Path.GetFileName(destination), keywords));
        }
    }

    /// <summary>To be called once the entries are where they go, and have their entries in the configurations there.</summary>
    public void KeepInStep(Before before, string physicalTarget, IEnumerable<TransferItem> items)
    {
        // (What failed halfway may be only partly there)
        foreach (Moved moved in before.Entries.Where(moved => Path.Exists(moved.Path)))
            if (!configs.KeywordsCarried(moved.Directory, moved.File, moved.Keywords))
                logger.LogError("{destination} was moved, but could not be given the keywords it had", moved.Path);

        if (items.Any(item => !item.IsDirectory))
            configs.KeepEmptyKeywordLists(physicalTarget);
        if (before.ReachedByOthers.Count == 0)
            return;
        foreach (string directory in configs.DirectoriesWithSettings())
            if (before.ReachedByOthers.Any(moved => locations.IsSameOrInside(directory, moved)))
                configs.KeepEmptyKeywordLists(directory);
    }
}
