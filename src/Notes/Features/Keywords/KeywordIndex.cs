using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Configuration;

namespace Notes.Features.Keywords;

/// <summary>
/// The keywords of all entries, and which of them the files of a directory can use (docs/administration/keywords.md, Using keywords). Made from
/// the settings of all directories when it is first asked for after some changed. They are in memory (<see cref="FolderConfigStore"/> reads all of
/// them when the app starts), so only what an operation changed since is read from disk, once.
/// </summary>
/// <remarks>Knows nothing of who may read what: that is asked where a keyword is used (<see cref="Markdown.References.ReferenceResolver"/>).</remarks>
public sealed class KeywordIndex(FolderConfigStore store, EntryLocations locations)
{
    /// <summary>All that the directories said at one time.</summary>
    /// <param name="Directories">The directories that say something about keywords, by their virtual path.</param>
    private sealed record Snapshot(long SettingsVersion, IReadOnlyDictionary<string, DirectoryKeywords> Directories)
    {
        /// <summary>What was asked for so far: by the directory that says which keywords count, or whose own do.</summary>
        public ConcurrentDictionary<string, KeywordSet> Sets { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly Lock _building = new();
    private volatile Snapshot? _snapshot;

    /// <summary>The keywords that the files in the directory (its virtual path, "" for the root) can use.</summary>
    public KeywordSet UsableIn(string virtualDirectory)
    {
        Snapshot snapshot = Current();
        if (snapshot.Directories.Count == 0)
            return KeywordSet.Empty;

        for (string? directory = virtualDirectory; directory is not null; directory = ParentOf(directory))
            if (snapshot.Directories.GetValueOrDefault(directory)?.IncludeFrom is { } sources)
                return snapshot.Sets.GetOrAdd(directory, _ => new KeywordSet(KeywordsFrom(snapshot, sources, directory)));

        // (The set of a directory that lists others is kept under its path too, but is never asked for here)
        return snapshot.Sets.GetOrAdd(virtualDirectory, _ => KeywordsFrom(snapshot, [new KeywordSource(".", false)], virtualDirectory) is { Count: > 0 } own
            ? new KeywordSet(own) : KeywordSet.Empty);
    }

    /// <summary>
    /// What the directories above the entry (its virtual path) say about its keywords, put together as if a single one did. It sets nothing if
    /// none does.
    /// </summary>
    public KeywordDefault DefaultFor(string virtualPath) => DefaultFor(Current(), virtualPath);

    private Snapshot Current()
    {
        if (_snapshot is { } known && known.SettingsVersion == store.SettingsVersion)
            return known;
        lock (_building)
        {
            // (Taken before anything is read: a change that comes in between makes it old at once)
            long version = store.SettingsVersion;
            if (_snapshot is { } built && built.SettingsVersion == version)
                return built;
            Dictionary<string, DirectoryKeywords> directories = new(StringComparer.OrdinalIgnoreCase);
            foreach (string directory in store.DirectoriesWithSettings())
                if (store.Get(directory).Keywords is { SaySomething: true } said && IsEntry(directory))
                    directories[locations.ToVirtualPath(directory)] = said;
            return _snapshot = new Snapshot(version, directories);
        }
    }

    /// <summary>
    /// Whether the settings in the directory (physical) are those of an entry: not of what a bridge hides. (An archived directory's stay next to
    /// its archive, which its unzipped copy hides.)
    /// </summary>
    private bool IsEntry(string directory)
        => string.Equals(locations.ConfigDirectoryOf(directory), directory, StringComparison.OrdinalIgnoreCase)
            && (!locations.IsHiddenByBridge(directory)
                || locations.UnzippedArchives.Any(archive => string.Equals(archive.MountPath, directory, StringComparison.OrdinalIgnoreCase)));

    private static List<EntryKeyword> KeywordsFrom(Snapshot snapshot, IReadOnlyList<KeywordSource> sources, string listedIn)
    {
        List<EntryKeyword> keywords = [];
        HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase); // (an entry that two sources have counts once)
        void Take(string virtualPath, IReadOnlyList<Keyword> own)
        {
            if (own.Count > 0 && taken.Add(virtualPath))
                keywords.AddRange(own.Select(keyword => Resolve(snapshot, virtualPath, keyword)).Where(keyword => KeywordNames.IsValid(keyword.Name))
                    .DistinctBy(keyword => keyword.Name));
        }
        void TakeFilesOf(string directory, DirectoryKeywords said)
        {
            foreach ((string file, IReadOnlyList<Keyword> own) in said.OfFiles)
                Take(directory == "" ? file : directory + "/" + file, own);
        }

        foreach (KeywordSource source in sources)
        {
            if (KeywordSources.PathOf(source.Path, listedIn) is not { } from)
                continue;
            if (!source.Recursive && snapshot.Directories.TryGetValue(from, out DirectoryKeywords? itself))
            {
                Take(from, itself.Own);
                TakeFilesOf(from, itself);
            }
            foreach ((string directory, DirectoryKeywords said) in snapshot.Directories)
                if (source.Recursive ? IsSameOrBelow(directory, from) : string.Equals(ParentOf(directory), from, StringComparison.OrdinalIgnoreCase))
                {
                    Take(directory, said.Own);
                    if (source.Recursive)
                        TakeFilesOf(directory, said);
                }
        }
        return keywords;
    }

    /// <summary>The keyword of the entry with what the directories above it say.</summary>
    private static EntryKeyword Resolve(Snapshot snapshot, string virtualPath, Keyword keyword)
    {
        if (!keyword.Inherit)
            return new EntryKeyword(keyword.Name, virtualPath, keyword.Style);
        KeywordDefault common = DefaultFor(snapshot, virtualPath);
        return new EntryKeyword(common.NamePrefix + keyword.Name, virtualPath, keyword.Style.Over(common.Style));
    }

    // (All of their prefixes, and otherwise the nearest one that says it)
    private static KeywordDefault DefaultFor(Snapshot snapshot, string virtualPath)
    {
        string prefix = "";
        KeywordStyle style = new();
        string? nearest = ParentOf(virtualPath);
        for (string? above = nearest; above is not null; above = ParentOf(above))
            if (snapshot.Directories.GetValueOrDefault(above)?.Default is { } common && (common.Recursive || above == nearest))
            {
                prefix = common.NamePrefix + prefix;
                style = style.Over(common.Style);
            }
        return new KeywordDefault(Recursive: false, prefix, style);
    }

    /// <summary>The virtual path of the directory above, or null for the root.</summary>
    private static string? ParentOf(string virtualPath)
        => virtualPath == "" ? null : virtualPath.LastIndexOf('/') is >= 0 and int end ? virtualPath[..end] : "";

    private static bool IsSameOrBelow(string virtualPath, string directory)
        => directory == "" || string.Equals(virtualPath, directory, StringComparison.OrdinalIgnoreCase)
            || virtualPath.StartsWith(directory + "/", StringComparison.OrdinalIgnoreCase);
}
