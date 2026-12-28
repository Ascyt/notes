using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Helpers;

namespace Notes.Features.OwnFiles;

/// <summary>
/// Which directories have which of the app's own files (<see cref="OwnFile"/>), so that finding out needs no look at the disk (principles.md,
/// 24): most directories have none. Each location (the root, a bridge, an unzipped archived folder) is walked once (<see cref="Walk"/>: when
/// the app starts, when it is mounted), and the index is kept up to date by what the app changes (<see cref="OwnFileStore"/>: the files it
/// writes, the trees that operations move, copy, delete, mount or unmount). A file added or deleted on the server by hand counts once a rescan
/// (a background job) found it. A location that wasn't walked, or couldn't be, is looked at on disk each time.
/// </summary>
public sealed class OwnFileIndex(EntryLocations locations)
{
    /// <summary>The directories (physical, normalized) that have a file of the kind, for each kind.</summary>
    private readonly Dictionary<OwnFile, ConcurrentDictionary<string, byte>> _directories =
        OwnFile.All.ToDictionary(file => file, _ => new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase));

    private static readonly OwnFile[] SettingsFiles = [.. OwnFile.All.Where(file => file.IsSettings)];

    /// <summary>The locations (by physical path) that were walked completely: only for them the index is the truth.</summary>
    private readonly ConcurrentDictionary<string, byte> _walked = new(StringComparer.OrdinalIgnoreCase);

    private long _changes;

    /// <summary>How often the index was changed, so that a rescan knows whether what it found is still all there is to it.</summary>
    public long Changes => Interlocked.Read(ref _changes);

    /// <summary>Whether the index knows about the directory (physical, normalized): it is in a location that was walked.</summary>
    public bool Knows(string directory)
        => locations.LocationOf(directory) is { } location && _walked.ContainsKey(location.PhysicalPath);

    /// <summary>Whether the directory has the file, as far as the index knows (see <see cref="Knows"/>).</summary>
    public bool Has(string directory, OwnFile file) => _directories[file].ContainsKey(directory);

    /// <summary>Whether the directory has any file with settings, as far as the index knows.</summary>
    public bool HasSettings(string directory) => Array.Exists(SettingsFiles, file => Has(directory, file));

    /// <summary>All the directories it knows to have the file.</summary>
    public IEnumerable<string> With(OwnFile file) => _directories[file].Keys;

    /// <summary>All the directories it knows to have a file with settings.</summary>
    public IReadOnlyCollection<string> WithSettings
        => SettingsFiles.SelectMany(file => _directories[file].Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public void Add(string directory, OwnFile file)
    {
        _directories[file][directory] = 0;
        Changed();
    }

    public void Remove(string directory, OwnFile file)
    {
        _ = _directories[file].TryRemove(directory, out _);
        Changed();
    }

    /// <summary>Forgets what it knows of the path and everything below it.</summary>
    public void Forget(string path)
    {
        foreach (ConcurrentDictionary<string, byte> directories in _directories.Values)
            foreach (string directory in directories.Keys)
                if (IsSameOrInside(directory, path))
                    _ = directories.TryRemove(directory, out _);
        Changed();
    }

    /// <summary>What it knows of the path and below it is now of <paramref name="to"/> (renamed or moved, nothing else changed).</summary>
    public void Move(string from, string to)
    {
        foreach (ConcurrentDictionary<string, byte> directories in _directories.Values)
            foreach (string directory in directories.Keys)
                if (IsSameOrInside(directory, from) && directories.TryRemove(directory, out _))
                    directories[to + directory[from.Length..]] = 0;
        Changed();
    }

    /// <summary>
    /// Takes in a walk of the path (<see cref="Walk"/>): what was known below it is replaced by what was found. Only what is of the path's
    /// location: another location whose directory is inside it (an unzipped archived folder, in the root's data) was not walked.
    /// </summary>
    public void Replace(string path, IEnumerable<FileInfo> found)
    {
        EntryLocation? location = locations.LocationOf(path);
        foreach (ConcurrentDictionary<string, byte> directories in _directories.Values)
            foreach (string directory in directories.Keys)
                if (IsSameOrInside(directory, path) && locations.LocationOf(directory) == location)
                    _ = directories.TryRemove(directory, out _);
        Add(found);
    }

    /// <summary>Takes in what a walk found, without forgetting anything.</summary>
    public void Add(IEnumerable<FileInfo> found)
    {
        foreach (FileInfo file in found)
            if (OwnFile.Of(file.Name) is { } kind)
                _directories[kind][file.DirectoryName!] = 0;
        Changed();
    }

    /// <summary>The location (physical path) was walked completely (<see cref="Replace"/>), or is gone (unmounted) or couldn't be walked.</summary>
    public void SetWalked(string location, bool walked)
    {
        if (walked)
            _walked[location] = 0;
        else
            _ = _walked.TryRemove(location, out _);
        Changed();
    }

    /// <summary>
    /// The app's own files at and below the directory, each directory listed once; links aren't followed. A location's own data (<c>_</c> in
    /// its root) is left out. Throws if a directory can't be read: then what the index would say about it is unknown.
    /// </summary>
    public static List<FileInfo> Walk(string directory, bool isLocationRoot)
    {
        List<FileInfo> found = [];
        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        Stack<(DirectoryInfo Directory, bool IsLocationRoot)> pending = new([(new DirectoryInfo(directory), isLocationRoot)]);
        while (pending.TryPop(out (DirectoryInfo Directory, bool IsLocationRoot) next))
            foreach (FileSystemInfo entry in next.Directory.EnumerateFileSystemInfos("*", options))
            {
                if (entry is DirectoryInfo inner)
                {
                    if (!(next.IsLocationRoot && entry.Name == PathService.ReservedName))
                        pending.Push((inner, false));
                }
                else if (OwnFile.IsOwnFile(entry.Name))
                    found.Add((FileInfo)entry);
            }
        return found;
    }

    private void Changed() => Interlocked.Increment(ref _changes);

    // (Both are normalized already, which PhysicalPaths would do again for every directory in the index)
    private static bool IsSameOrInside(string path, string folder)
        => string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
           || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
