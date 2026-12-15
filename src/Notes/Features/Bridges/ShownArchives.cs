using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.Bridges;

/// <summary>
/// Archived folders shown as if they were unzipped, though they aren't, for a check of what is in them (<see cref="EntryLocations.Show"/>). Each
/// is mounted at the path its unzipped copy would have, so that the permissions, passwords and addresses of what is in it are the same as if it
/// were; what is in its directories is what was read of its archive. Nothing of it is on the disk, so only its names can be asked for.
/// </summary>
public sealed class ShownArchives
{
    private readonly Dictionary<string, List<FileSystemInfo>> _directories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders, each after the one it is in.</summary>
    internal MountedLocations Mounted { get; } = new([]);

    internal void Mount(EntryLocation archive) => Mounted.Add(archive);

    /// <summary>Adds a directory (by the path it would have), with nothing in it yet. Whether it wasn't there.</summary>
    internal bool AddDirectory(string path) => _directories.TryAdd(Normalize(path), []);

    /// <summary>Adds a file or directory to a directory that was added.</summary>
    internal void AddEntry(string directory, FileSystemInfo entry) => _directories[Normalize(directory)].Add(entry);

    /// <summary>The directories that were added.</summary>
    internal IReadOnlyCollection<string> Directories => _directories.Keys;

    internal bool IsDirectory(string path) => _directories.ContainsKey(Normalize(path));

    /// <summary>What is in the directory, or null if it isn't one of them.</summary>
    internal IReadOnlyList<FileSystemInfo>? EntriesIn(string directory) => _directories.GetValueOrDefault(Normalize(directory));
}

/// <summary>Locations mounted among the entries, found by their paths without looking at each of them.</summary>
internal sealed class MountedLocations
{
    private readonly List<EntryLocation> _all = [];
    private readonly Dictionary<string, EntryLocation> _byPhysicalPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EntryLocation> _byMountPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<EntryLocation>> _byDirectory = new(StringComparer.OrdinalIgnoreCase);

    public MountedLocations(IEnumerable<EntryLocation> locations)
    {
        foreach (EntryLocation location in locations)
            Add(location);
    }

    /// <summary>In the order they were given in: each after the one it is in.</summary>
    public IReadOnlyList<EntryLocation> All => _all;

    /// <summary>(Only while nothing else uses it: several threads may look at those that are in use.)</summary>
    public void Add(EntryLocation location)
    {
        _all.Add(location);
        _byPhysicalPath[location.PhysicalPath] = location;
        if (location.MountPath is not { } mountPath)
            return;
        _byMountPath[mountPath] = location;
        string directory = Path.GetDirectoryName(mountPath)!;
        if (!_byDirectory.TryGetValue(directory, out List<EntryLocation>? there))
            _byDirectory[directory] = there = [];
        there.Add(location);
    }

    /// <summary>The one whose physical directory this is (normalized), or null.</summary>
    public EntryLocation? OfPhysicalPath(string path) => _byPhysicalPath.GetValueOrDefault(path);

    /// <summary>Whether one is mounted at the path (normalized).</summary>
    public bool IsMountedAt(string path) => _byMountPath.ContainsKey(path);

    /// <summary>Those mounted right inside the directory (normalized).</summary>
    public IReadOnlyList<EntryLocation> In(string directory) => _byDirectory.GetValueOrDefault(directory) ?? [];
}
