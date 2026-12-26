using Notes.Features.Helpers;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.Bridges;

/// <summary>A physical directory that holds part of the entries: the root (<c>Config:Dir</c>), or a bridge.</summary>
/// <param name="VirtualPath">Where it is among the entries: <c>""</c> for the root, otherwise like <c>hdd/archive</c>, spelled as configured.</param>
/// <param name="PhysicalPath">Its physical directory (full, without a separator at the end).</param>
/// <param name="MountPath">
/// For a bridge, the physical path it would have in the directory above it if it weren't a bridge. Whatever is there on disk is hidden by
/// the bridge. Null for the root.
/// </param>
/// <param name="KeepsHistory">Whether it has a history of its own (<c>History:Enabled</c>).</param>
/// <param name="IsArchive">
/// Whether it is the unzipped copy of an archived folder (see docs/development/zipped-folders.md), mounted while it is unzipped where the folder
/// is (<paramref name="MountPath"/>, which holds the archive and the folder's own configuration), rather than a bridge of the configuration.
/// </param>
public sealed record EntryLocation(string VirtualPath, string PhysicalPath, string? MountPath, bool KeepsHistory, bool IsArchive = false)
{
    public bool IsRoot => MountPath is null;

    /// <summary>The virtual name of the directory (for a bridge, not that of its physical directory).</summary>
    public string Name => VirtualPath[(VirtualPath.LastIndexOf('/') + 1)..];

    /// <summary>The folder for the app's own data of this location (temporary files, the history), which is never part of the entries.</summary>
    public string DataDirectory => Path.Combine(PhysicalPath, PathService.ReservedName);
}

/// <summary>A file or directory inside a directory, with the name it has there (a bridge's differs from that of its physical directory).</summary>
public readonly record struct ChildEntry(FileSystemInfo Entry, string Name);

/// <summary>
/// Where the entries are on disk: the root (<c>Config:Dir</c>) and the bridges (<c>Config:Bridges</c>), each a virtual directory kept in a physical
/// directory of its own (see docs/administration/bridges.md). Physical paths are what the app works with, so everything that goes from an
/// entry to the directory it is in, or to what is in a directory, asks here instead of looking at the physical directories: a bridge's
/// physical directory is not inside the one it is in as far as the app is concerned.
/// </summary>
/// <remarks>
/// The physical directories never overlap, so every physical path belongs to at most one location. A bridge hides whatever is on disk where
/// it is mounted (<see cref="EntryLocation.MountPath"/>), so that a virtual path always means one thing.
/// </remarks>
public sealed class EntryLocations
{
    public EntryLocations(Config config)
    {
        Root = new EntryLocation("", Normalize(config.Dir), MountPath: null, config.History.Enabled);

        // The bridges above first, so that a bridge inside another is mounted in the physical directory of that one
        List<EntryLocation> all = [Root];
        foreach ((BridgeConfig bridge, string virtualPath) in config.Bridges.Select(bridge => (bridge, ValidVirtualPath(bridge))).OrderBy(pair
            => SegmentsOf(pair.Item2).Length))
        {
            if (string.IsNullOrWhiteSpace(bridge.Physical) || !Path.IsPathFullyQualified(bridge.Physical))
                throw Invalid(bridge.Virtual, "its physical directory must be a full path");
            string physicalPath = Normalize(bridge.Physical);

            if (all.Any(other => string.Equals(other.VirtualPath, virtualPath, StringComparison.OrdinalIgnoreCase)))
                throw Invalid(bridge.Virtual, "another bridge has the same virtual path");
            // Two virtual paths for the same files would give them two sets of permissions
            if (all.FirstOrDefault(other => PhysicalPaths.IsSameOrInside(physicalPath, other.PhysicalPath)
                || PhysicalPaths.IsSameOrInside(other.PhysicalPath, physicalPath)) is { } overlapping)
                throw Invalid(bridge.Virtual,
                    $"its physical directory overlaps that of {(overlapping.IsRoot ? "the entries (Config:Dir)" : "the bridge /" + overlapping.VirtualPath)}");

            EntryLocation above = DeepestLocationOf(all, ParentOfVirtual(virtualPath));
            string mountPath = Path.Combine([above.PhysicalPath, .. SegmentsOf(virtualPath).Skip(SegmentsOf(above.VirtualPath).Length)]);
            all.Add(new EntryLocation(virtualPath, physicalPath, mountPath, bridge.History.Enabled));
        }

        _configured = new MountedLocations(all);
        Bridges = [.. all.Skip(1)];
    }

    /// <summary>The root and the bridges of the configuration, each bridge after the one it is in.</summary>
    private readonly MountedLocations _configured;

    /// <summary>
    /// The archived folders that are unzipped now, each after the one it is in (an archived folder inside another is only unzipped once that
    /// one is). Replaced as a whole when one comes or goes, so that a reader always sees one state of them.
    /// </summary>
    private volatile MountedLocations _archives = new([]);

    private readonly Lock _archivesLock = new();

    /// <summary>What is shown as unzipped besides those, to the work on this flow only (<see cref="Show"/>).</summary>
    private readonly AsyncLocal<Showing?> _shown = new();

    private ShownArchives? Shown => _shown.Value?.Archives;

    /// <summary>
    /// Until the result is disposed, the archived folders count as unzipped for what is asked on this flow (for a check that doesn't wait:
    /// nothing else may be done with them, as they aren't on the disk).
    /// </summary>
    public IDisposable Show(ShownArchives archives)
    {
        Showing? before = _shown.Value;
        return _shown.Value = new Showing(archives, () => _shown.Value = before);
    }

    private sealed class Showing(ShownArchives archives, Action end) : IDisposable
    {
        /// <summary>Null once it ended, also for work that was started meanwhile and goes on (which keeps the values of the flow it began on).</summary>
        public ShownArchives? Archives { get; private set; } = archives;

        public void Dispose()
        {
            Archives = null;
            end();
        }
    }

    /// <summary>Whether the path (physical) is a directory of those that are only shown (<see cref="Show"/>), where the disk can't be asked.</summary>
    public bool IsShownDirectory(string physicalPath) => Shown?.IsDirectory(physicalPath) == true;

    /// <summary>What is in the directory (physical), if it is one of those that are only shown (<see cref="Show"/>); null otherwise.</summary>
    public IReadOnlyList<FileSystemInfo>? ShownEntriesIn(string physicalDirectory) => Shown?.EntriesIn(physicalDirectory);

    public EntryLocation Root { get; }

    /// <summary>The root, the bridges, and the archived folders that are unzipped now; each after the one it is in.</summary>
    public IReadOnlyList<EntryLocation> All => [.. _configured.All, .. UnzippedArchives];

    /// <summary>The bridges of the configuration (not the archived folders, which come and go).</summary>
    public IReadOnlyList<EntryLocation> Bridges { get; }

    /// <summary>What finds them: those of the configuration, the archived folders that are unzipped now, and those that are shown so.</summary>
    private IEnumerable<MountedLocations> Mounts
        => Shown is { } shown ? [_configured, _archives, shown.Mounted] : [_configured, _archives];

    /// <summary>The archived folders that are unzipped now.</summary>
    public IReadOnlyList<EntryLocation> UnzippedArchives => Shown is { } shown ? [.. _archives.All, .. shown.Mounted.All] : _archives.All;

    /// <summary>
    /// Mounts the unzipped copy of an archived folder where the folder is, so that what is in it is found there (as for a bridge). The
    /// folder's own configuration stays where it is (<see cref="ConfigDirectoryOf"/>).
    /// </summary>
    /// <param name="folderPath">The physical path of the archived folder (where its archive and configuration are).</param>
    public EntryLocation MountArchive(string folderPath, string unzippedPath, bool keepsHistory)
    {
        EntryLocation location = new(ToVirtualPath(folderPath), Normalize(unzippedPath), Normalize(folderPath), keepsHistory, IsArchive: true);
        lock (_archivesLock)
        {
            if (_archives.OfPhysicalPath(location.PhysicalPath) is not null)
                throw new InvalidOperationException($"{unzippedPath} is mounted already.");
            _archives = new MountedLocations([.. _archives.All, location]);
        }
        // (Its configurations are now those of its folder's path)
        RequestLookups.Changed();
        return location;
    }

    /// <summary>Takes the unzipped copy away from where it was mounted (before it is zipped), with every one mounted inside it.</summary>
    public void UnmountArchive(EntryLocation archive)
    {
        lock (_archivesLock)
            _archives = new MountedLocations(_archives.All.Where(other => !PhysicalPaths.IsSameOrInside(other.PhysicalPath, archive.PhysicalPath)));
        RequestLookups.Changed();
    }

    /// <summary>
    /// The directory whose <c>.config.json</c> is the directory's configuration: the directory itself, but for the unzipped copy of an archived
    /// folder, whose own configuration stays with the archive (so that it can be read while the folder is zipped).
    /// </summary>
    public string ConfigDirectoryOf(string physicalDirectory)
        => BridgeOf(physicalDirectory) is { IsArchive: true } archive ? archive.MountPath! : physicalDirectory;

    /// <summary>
    /// Checks on disk what the configuration can't say by itself, once the root exists: every bridge's physical directory exists (and is no link,
    /// whose target could change), and so does the directory it is mounted in, as the app finds it (<paramref name="findDirectory"/>, given a
    /// virtual path). Throws an <see cref="InvalidOperationException"/> otherwise. What a bridge hides on disk is logged.
    /// </summary>
    public void CheckOnDisk(Func<string, string?> findDirectory, ILogger logger)
    {
        foreach (EntryLocation bridge in Bridges)
        {
            DirectoryInfo physical = new(bridge.PhysicalPath);
            if (!physical.Exists)
                throw Invalid(bridge.VirtualPath, "its physical directory does not exist");
            if (physical.LinkTarget is not null)
                throw Invalid(bridge.VirtualPath, "its physical directory is a link (give the directory it leads to instead)");

            string parentVirtual = ParentOfVirtual(bridge.VirtualPath);
            string? parent = findDirectory(parentVirtual);
            if (parent is null || !Directory.Exists(parent) || !IsSame(parent, Path.GetDirectoryName(bridge.MountPath)!))
                throw Invalid(bridge.VirtualPath, $"the directory it is in (/{parentVirtual}) does not exist, or is spelled differently on disk");

            if (Path.Exists(bridge.MountPath))
                logger.LogWarning("The bridge /{bridge} hides {hidden}, which is there on disk where it is mounted", bridge.VirtualPath,
                    bridge.MountPath);
        }
    }

    /// <summary>The location whose physical directory the path is in (or is), or null if it is outside of all of them.</summary>
    public EntryLocation? LocationOf(string physicalPath)
    {
        // The nearest one above: those inside another are in its directory
        MountedLocations[] mounts = [.. Mounts];
        for (string? path = Normalize(physicalPath); path is not null; path = Path.GetDirectoryName(path))
            foreach (MountedLocations mounted in mounts)
                if (mounted.OfPhysicalPath(path) is { } location)
                    return location;
        return null;
    }

    /// <summary>
    /// The root or the bridge the physical path is in, also for one in the unzipped copy of an archived folder (which comes and goes): what is
    /// kept in the app's data there is on the same disk, and stays.
    /// </summary>
    public EntryLocation ConfiguredLocationOf(string physicalPath)
    {
        for (string? path = Normalize(physicalPath); path is not null; path = Path.GetDirectoryName(path))
            if (_configured.OfPhysicalPath(path) is { } location)
                return location;
        return Root;
    }

    /// <summary>The location the virtual path is in: the deepest bridge it is at or below, or the root.</summary>
    public EntryLocation LocationOfVirtual(string virtualPath)
        => DeepestLocationOf(All, string.Join('/', SegmentsOf(virtualPath)));

    /// <summary>The bridge (or unzipped archived folder) at exactly the virtual path (in any case), or null.</summary>
    public EntryLocation? BridgeAt(string virtualPath)
    {
        string path = string.Join('/', SegmentsOf(virtualPath));
        return All.FirstOrDefault(bridge => !bridge.IsRoot && string.Equals(bridge.VirtualPath, path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The bridge (or unzipped archived folder) whose physical directory this is, or null.</summary>
    public EntryLocation? BridgeOf(string physicalDirectory)
    {
        string path = Normalize(physicalDirectory);
        return Mounts.Select(mounted => mounted.OfPhysicalPath(path)).FirstOrDefault(location => location is { IsRoot: false });
    }

    /// <summary>
    /// Whether the path is where a bridge (or unzipped archived folder) is mounted, or inside it: whatever is there on disk is hidden by it (for
    /// an archived folder, its archive and its own configuration).
    /// </summary>
    public bool IsHiddenByBridge(string physicalPath)
    {
        MountedLocations[] mounts = [.. Mounts];
        for (string? path = Normalize(physicalPath); path is not null; path = Path.GetDirectoryName(path))
            if (mounts.Any(mounted => mounted.IsMountedAt(path)))
                return true;
        return false;
    }

    /// <summary>Whether the path (that may not exist) is part of the entries: in one of the locations, and not hidden by a bridge.</summary>
    public bool Contains(string physicalPath)
        => LocationOf(physicalPath) is not null && !IsHiddenByBridge(physicalPath);

    /// <summary>The virtual path of the physical one, with <c>/</c> and without one at the start; <c>""</c> for the root.</summary>
    public string ToVirtualPath(string physicalPath)
    {
        string path = Normalize(physicalPath);
        EntryLocation location = LocationOf(path) ?? Root;
        string relative = Path.GetRelativePath(location.PhysicalPath, path).Replace('\\', '/');
        if (relative == ".")
            return location.VirtualPath;
        return location.IsRoot ? relative : location.VirtualPath + "/" + relative;
    }

    /// <summary>The directory the entry is in as far as the app is concerned (for a bridge, where it is mounted); null for the root.</summary>
    public string? ParentOf(string physicalPath)
    {
        string path = Normalize(physicalPath);
        if (BridgeOf(path) is { } bridge)
            return Path.GetDirectoryName(bridge.MountPath);
        return IsSame(path, Root.PhysicalPath) ? null : Path.GetDirectoryName(path);
    }

    /// <summary>The virtual name of the entry (for a bridge, not that of its physical directory).</summary>
    public string NameOf(string physicalPath)
        => BridgeOf(physicalPath)?.Name ?? Path.GetFileName(Normalize(physicalPath));

    /// <summary>The bridges (and unzipped archived folders) mounted right inside the physical directory.</summary>
    public IEnumerable<EntryLocation> BridgesIn(string physicalDirectory)
    {
        string path = Normalize(physicalDirectory);
        return Mounts.SelectMany(mounted => mounted.In(path));
    }

    /// <summary>
    /// Whether the entry is a bridge or has one somewhere inside it. It can't be moved, renamed or deleted then: the configuration puts the
    /// bridge where it is.
    /// </summary>
    public bool HoldsBridge(string physicalPath)
        => BridgesAtOrBelow(physicalPath).Any();

    /// <summary>
    /// The bridges of the configuration at the entry or somewhere inside it, the ones above first. (Not the unzipped archived folders: they are
    /// zipped before what holds them is moved or deleted.)
    /// </summary>
    public IEnumerable<EntryLocation> BridgesAtOrBelow(string physicalPath)
    {
        string virtualPath = ToVirtualPath(physicalPath);
        return Bridges.Where(bridge => IsSameOrInsideVirtual(bridge.VirtualPath, virtualPath));
    }

    /// <summary>
    /// Whether <paramref name="inner"/> is <paramref name="outer"/> or somewhere inside it, as far as the app is concerned (also across
    /// bridges).
    /// </summary>
    public bool IsSameOrInside(string inner, string outer)
        => IsSameOrInsideVirtual(ToVirtualPath(inner), ToVirtualPath(outer));

    /// <summary>
    /// Whether a new entry may be put at the path: nothing is there on disk under that name in any case, and it is not where a bridge is mounted.
    /// Names are the same in any case throughout the entries (paths are found ignoring it, and so are the entries of the configuration), also on a
    /// file system that tells cases apart: there, "Secret.md" next to "secret.md" would share its permissions, and deleting it would take them away.
    /// </summary>
    public bool IsFree(string physicalPath)
        => !Path.Exists(physicalPath) && !IsHiddenByBridge(physicalPath) && !HasEntryNamedInAnyCase(Path.GetDirectoryName(physicalPath)!,
            Path.GetFileName(physicalPath));

    /// <summary>Whether the directory has an entry of the name, in any case. If it can't be told, it counts as taken.</summary>
    private static bool HasEntryNamedInAnyCase(string directory, string name)
    {
        bool Matches(string pattern)
        {
            EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = false, MatchType = MatchType.Simple,
                MatchCasing = MatchCasing.CaseInsensitive };
            return new DirectoryInfo(directory).EnumerateFileSystemInfos(pattern, options).Any(entry => string.Equals(entry.Name, name,
                StringComparison.OrdinalIgnoreCase));
        }

        try
        {
            // The name as a pattern (one with * or ? in it matches more than itself, hence the comparison); everything for a name the
            // enumeration refuses as a pattern
            try
            {
                return Matches(name);
            }
            catch (ArgumentException)
            {
                return Matches("*");
            }
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing can be put there, which whoever tries finds out
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// The folder for temporary files of the <paramref name="kind"/> in the location the path is in, so that they are on the same volume as
    /// what they become (putting them in place is a rename then, which happens at once).
    /// </summary>
    public string TempDirectoryFor(string physicalPath, string kind)
        => Path.Combine((LocationOf(physicalPath) ?? Root).DataDirectory, "temp", kind);

    /// <summary>
    /// What is in the directory as far as the app is concerned: what is on disk, without what a bridge hides, and the bridges mounted in it.
    /// Throws as <see cref="DirectoryInfo.EnumerateFileSystemInfos(string, EnumerationOptions)"/> does.
    /// </summary>
    public IEnumerable<ChildEntry> ListDirectory(DirectoryInfo directory, EnumerationOptions options)
    {
        List<EntryLocation> mounted = [.. BridgesIn(directory.FullName)];
        HashSet<string> hidden = new(mounted.Select(bridge => bridge.MountPath!), StringComparer.OrdinalIgnoreCase);
        foreach (FileSystemInfo entry in ShownEntriesIn(directory.FullName) ?? directory.EnumerateFileSystemInfos("*", options))
        {
            if (!hidden.Contains(entry.FullName))
                yield return new ChildEntry(entry, entry.Name);
        }

        foreach (EntryLocation bridge in mounted)
            yield return new ChildEntry(new DirectoryInfo(bridge.PhysicalPath), bridge.Name);
    }

    private static EntryLocation DeepestLocationOf(IEnumerable<EntryLocation> locations, string virtualPath)
        => locations.Where(location => IsSameOrInsideVirtual(virtualPath, location.VirtualPath))
            .MaxBy(location => SegmentsOf(location.VirtualPath).Length)!;

    private static string ValidVirtualPath(BridgeConfig bridge)
    {
        string[] names = SegmentsOf(bridge.Virtual ?? "");
        if (names.Length == 0)
            throw Invalid(bridge.Virtual, "the root can't be a bridge");
        if (!names.All(PathService.IsValid))
            throw Invalid(bridge.Virtual, "its virtual path has a name that no entry can have");
        return string.Join('/', names);
    }

    private static InvalidOperationException Invalid(string? virtualPath, string why)
        => new($"Config:Bridges: the bridge '{virtualPath}' is not valid: {why}.");

    private static string[] SegmentsOf(string virtualPath)
        => virtualPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    private static string ParentOfVirtual(string virtualPath)
        => virtualPath.LastIndexOf('/') is var slash and >= 0 ? virtualPath[..slash] : "";

    private static bool IsSameOrInsideVirtual(string inner, string outer)
        => outer == "" || string.Equals(inner, outer, StringComparison.OrdinalIgnoreCase) || inner.StartsWith(outer + "/",
            StringComparison.OrdinalIgnoreCase);
}
