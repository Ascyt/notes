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
    }

    public Before Find(TransferKind kind, string physicalTarget, IEnumerable<TransferItem> items)
    {
        Before before = new();
        if (kind != TransferKind.Move)
            return before;

        foreach (TransferItem item in items)
        {
            string destination = Path.Combine(physicalTarget, item.Name);
            Add(item.Source, destination, item.IsDirectory);
            // (Those inside it are in files with settings, which only come along where the user may manage them)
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

    /// <summary>To be called once the entries are where they go, and have their entries in the settings there.</summary>
    public void Carry(Before before)
    {
        // (What failed halfway may be only partly there)
        foreach (Moved moved in before.Entries.Where(moved => Path.Exists(moved.Path)))
            if (!configs.KeywordsCarried(moved.Directory, moved.File, moved.Keywords))
                logger.LogError("{destination} was moved, but could not be given the keywords it had", moved.Path);
    }
}
