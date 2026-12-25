using Notes.Features.Bridges;

namespace Notes.Features.Helpers;

public interface IPathService
{
    /// <summary>Whether the name is usable as a single file or directory name.</summary>
    bool IsValidName(string name);
    /// <summary>
    /// The physical path of the existing file or directory at the virtual virtual path, or null if there is none or the path isn't valid.
    /// </summary>
    string? ToPhysicalPath(string virtualPath);

    /// <summary>
    /// The existing entries at the virtual paths, each found like <see cref="ToPhysicalPath"/> finds it (null where that gives null; the root for
    /// an empty path). A directory that several of the paths go through is listed only once, so many paths in the same directory (a selection)
    /// cost about as much as one: on a slow disk, listing a directory again for every path is what takes the time.
    /// </summary>
    IReadOnlyList<FileSystemInfo?> FindEntries(IReadOnlyList<string> virtualPaths);

    /// <summary>The virtual path of the physical one (see <see cref="EntryLocations.ToVirtualPath"/>), but <c>.</c> for the root.</summary>
    string ToVirtualPath(string physicalPath);
}

/// <summary>Finds the physical virtual paths, through the bridges (<see cref="EntryLocations"/>).</summary>
public sealed class PathService(EntryLocations locations, RequestLookups? lookups = null) : IPathService
{
    /// <summary>Hidden and system entries are entries like any other, and a directory that can't be read must not look empty.</summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    public string? ToPhysicalPath(string virtualPath)
        => Resolve(virtualPath, FindEntryOnce)?.FullName;

    /// <summary>
    /// <see cref="FindEntry"/>, and whether it is a link, looked at once per request: the checks of a request ask for the paths along its
    /// path again and again, each of which goes through the same directories.
    /// </summary>
    private FileSystemInfo? FindEntryOnce(string directory, string name)
        => locations.ShownEntriesIn(directory) is { } shown ? Listing.Of(shown).Find(name)
            : lookups is null ? FindEntry(directory, name)
            : lookups.Get("entry", directory + Path.DirectorySeparatorChar + name, _ => FindEntry(directory, name) is { } entry && !IsLink(entry)
                ? entry
                : null);

    public IReadOnlyList<FileSystemInfo?> FindEntries(IReadOnlyList<string> virtualPaths)
    {
        // What was found in each directory, by name, for all of the paths
        Dictionary<string, Listing> listings = new(StringComparer.Ordinal);
        Dictionary<(string Directory, string Name), FileSystemInfo?> found = [];

        FileSystemInfo? FindListed(string directory, string name)
        {
            if (found.TryGetValue((directory, name), out FileSystemInfo? known))
                return known;

            if (!listings.TryGetValue(directory, out Listing? listing))
                listings[directory] = listing = locations.ShownEntriesIn(directory) is { } shown ? Listing.Of(shown) : Listing.Of(directory);

            // Looked at for links only once, not for every path that goes through it
            FileSystemInfo? entry = listing.Find(name);
            return found[(directory, name)] = entry is null || IsLink(entry) ? null : entry;
        }

        return [..virtualPaths.Select(virtualPath => Resolve(virtualPath, FindListed, linksChecked: true))];
    }

    /// <summary>
    /// Walks down from the root one directory at a time. A segment is only followed if it names a bridge, or an entry that actually exists in
    /// the current directory (as <paramref name="find"/> finds it), so the result is made of paths the configuration or the filesystem itself
    /// gave and can never lead out of the root (no "..", drive letters, UNC paths or the like get this far). Links are never followed: they
    /// could point out of the root.
    /// </summary>
    /// <param name="linksChecked">Whether <paramref name="find"/> already leaves out links.</param>
    private FileSystemInfo? Resolve(string virtualPath, Func<string, string, FileSystemInfo?> find, bool linksChecked = false)
    {
        FileSystemInfo current = new DirectoryInfo(locations.Root.PhysicalPath);
        string walked = "";

        foreach (string name in virtualPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!IsValidName(name))
                return null;

            // A bridge goes before whatever is on disk at its place, which it hides
            walked = walked == "" ? name : walked + "/" + name;
            if (locations.BridgeAt(walked) is { } bridge)
            {
                if (!locations.IsShownDirectory(bridge.PhysicalPath)
                    && !(lookups?.IsDirectory(bridge.PhysicalPath) ?? Directory.Exists(bridge.PhysicalPath)))
                    return null;
                current = new DirectoryInfo(bridge.PhysicalPath);
                continue;
            }

            FileSystemInfo? entry = find(current.FullName, name);
            if (entry is null || (!linksChecked && IsLink(entry)))
                return null;

            current = entry;
        }

        return current;
    }

    /// <summary>
    /// Whether the entry (as a listing returned it) is a link, which is never followed: it could lead out of the root. A link always has the
    /// reparse point attribute, which the listing already knows; only then is the link itself looked at (on Windows, other things have that
    /// attribute too, e.g. files kept in the cloud). Asking every entry for its link target would cost a call to the disk for each.
    /// If the entry can't be looked at, it counts as a link.
    /// </summary>
    public static bool IsLink(FileSystemInfo entry)
    {
        try
        {
            return (entry.Attributes & FileAttributes.ReparsePoint) != 0 && entry.LinkTarget is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// The entry called <paramref name="name"/> in the directory, or null if there is none (or the directory can't be read). Names are
    /// compared ignoring case; where the filesystem has several that only differ in case, the one spelled exactly the same wins.
    /// </summary>
    private static FileSystemInfo? FindEntry(string directory, string name)
    {
        try
        {
            // The name as a pattern: the directory is still read through, but only what matches becomes an entry. (A name with * or ? in it
            // matches more than itself, so what matches is compared once more.)
            EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = false, MatchType = MatchType.Simple,
                MatchCasing = MatchCasing.CaseInsensitive };
            FileSystemInfo? caseless = null;
            foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos(name, options))
            {
                if (entry.Name == name)
                    return entry;
                if (caseless is null && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
                    caseless = entry;
            }

            return caseless;
        }
        catch (ArgumentException)
        {
            // A name the enumeration refuses as a pattern
            return Listing.Of(directory).Find(name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Everything in one directory, by name. Empty if the directory can't be read (or isn't one).</summary>
    private sealed class Listing
    {
        private readonly Dictionary<string, FileSystemInfo> _exact = new(StringComparer.Ordinal);
        private readonly Dictionary<string, FileSystemInfo> _caseless = new(StringComparer.OrdinalIgnoreCase);

        public static Listing Of(string directory)
        {
            try
            {
                return Of(new DirectoryInfo(directory).EnumerateFileSystemInfos("*", ListOptions));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return new Listing();
            }
        }

        public static Listing Of(IEnumerable<FileSystemInfo> entries)
        {
            Listing listing = new();
            foreach (FileSystemInfo entry in entries)
            {
                listing._exact[entry.Name] = entry;
                _ = listing._caseless.TryAdd(entry.Name, entry);
            }
            return listing;
        }

        /// <summary>Like <see cref="FindEntry"/>: ignoring case, but the exact spelling first.</summary>
        public FileSystemInfo? Find(string name)
            => _exact.GetValueOrDefault(name) ?? _caseless.GetValueOrDefault(name);
    }

    public string ToVirtualPath(string physicalPath)
        => locations.ToVirtualPath(physicalPath) is var virtualPath and not "" ? virtualPath : ".";

    /// <summary>
    /// Name of the folder in the root directory (and in the physical directory of each bridge) for the app's own data (temp files, the history).
    /// It is
    /// not a valid name, so no path, upload or rename can ever lead to it, and listings skip it.
    /// </summary>
    public const string ReservedName = "_";

    /// <summary>
    /// Name of the file in every directory that holds its configuration, such as its options (see docs/administration/configuration.md). It is
    /// never listed, and not a valid name, so no path, upload, create or rename can ever lead to it: only the configuration editor reads and
    /// writes it.
    /// </summary>
    public const string ConfigFileName = ".config.json";

    /// <summary>
    /// Name of the file in every directory that holds its permissions (see docs/administration/permissions.md). Treated as
    /// <see cref="ConfigFileName"/>, but only admins ever see what is in it.
    /// </summary>
    public const string PermsFileName = ".perms.json";

    /// <summary>
    /// Name of the file that makes a directory a list (see docs/administration/lists.md). No entry either, but no secret as the settings are:
    /// it goes along with its directory, whoever copies, moves or downloads that.
    /// </summary>
    public const string ListDefinitionFileName = ".listdef.json";

    /// <summary>
    /// The names of the files of a directory that are no entries. The permissions first, for whoever puts them somewhere one by one: the
    /// directory is then never there without them. The configuration last: with it there, all of them are.
    /// </summary>
    public static IReadOnlyList<string> OwnFileNames { get; } = [PermsFileName, ListDefinitionFileName, ConfigFileName];

    /// <summary>Whether the name is that of one of the <see cref="OwnFileNames"/>.</summary>
    public static bool IsOwnFile(string? name)
        => IsSettingsFile(name) || IsListDefinition(name);

    public static bool IsListDefinition(string? name)
        => string.Equals(name, ListDefinitionFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the name is that of one of the two files that hold a directory's settings: its configuration or its permissions.</summary>
    public static bool IsSettingsFile(string? name)
        => string.Equals(name, ConfigFileName, StringComparison.OrdinalIgnoreCase)
           || string.Equals(name, PermsFileName, StringComparison.OrdinalIgnoreCase);

    public bool IsValidName(string name)
        => IsValid(name);

    /// <summary>The rules of <see cref="IsValidName"/>, for those that have no service at hand.</summary>
    /// <remarks>
    /// Windows drops dots (and spaces) at the end of a name, so there "x." is another spelling of "x" (and ".config.json." one of the
    /// configuration file). Such names are refused everywhere, so that what a name means doesn't depend on where the entries are kept.
    /// </remarks>
    public static bool IsValid(string name)
        => !string.IsNullOrWhiteSpace(name)
           && name == name.Trim()
           && !name.EndsWith('.')
           && name is not ("." or ".." or ReservedName)
           && !IsOwnFile(name)
           // The archive of an archived folder (and the one being written): reserved everywhere, so that one is never taken for a user's file
           && !ZippedFolders.ArchivedFolder.IsArchiveFileName(name)
           && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
           && !name.Contains('\\');
}
