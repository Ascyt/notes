using System.Text;
using Notes.Features.Bridges;
using Notes.Features.Helpers;

namespace Notes.Features.OwnFiles;

/// <summary>
/// Reads, writes and deletes the app's own files (<see cref="OwnFile"/>) as texts, and knows which directory has which. What is in them is for
/// others: <see cref="Configuration.FolderConfigStore"/> for the settings, an <see cref="OwnFileStates{TState}"/> for any other.
/// </summary>
/// <remarks>
/// Whoever writes or deletes one holds the lock of its directory (<see cref="EntryLocks"/>); the store takes none itself. Whoever moves, copies
/// or deletes directories tells <see cref="Configuration.FolderConfigStore"/>, which passes it on.
/// </remarks>
public sealed class OwnFileStore(EntryLocations locations, ILogger<OwnFileStore> logger)
{
    /// <summary>Which directories have which files: for those it knows, no look at the disk is needed to find out.</summary>
    internal OwnFileIndex Index { get; } = new(locations);

    /// <summary>
    /// Goes up whenever what any of the files say may have changed (after it did), so that what is made of them knows when to look again.
    /// </summary>
    public long Version => Interlocked.Read(ref _version);

    private long _version;

    internal void Changed()
    {
        _ = Interlocked.Increment(ref _version);
        RequestLookups.Changed();
    }

    /// <summary>The file of the directory, whether it is there or not (for the unzipped copy of an archived folder, next to its archive).</summary>
    public string PathOf(string physicalDirectory, OwnFile file)
        => Path.Combine(locations.ConfigDirectoryOf(physicalDirectory), file.Name);

    /// <summary>Whether the app is told of what becomes of the files of the directory: it could look through its location.</summary>
    public bool Knows(string physicalDirectory) => Index.Knows(IndexedDirectoryOf(physicalDirectory));

    /// <summary>Whether the directory may have the file: false where that is known without a look at the disk, as for most directories.</summary>
    public bool MayHave(string physicalDirectory, OwnFile file)
    {
        string directory = IndexedDirectoryOf(physicalDirectory);
        return !Index.Knows(directory) || Index.Has(directory, file);
    }

    private string IndexedDirectoryOf(string physicalDirectory)
        => Path.TrimEndingDirectorySeparator(locations.ConfigDirectoryOf(physicalDirectory));

    /// <summary>The text of the file as it is on disk, or null if there is none.</summary>
    public string? ReadText(string physicalDirectory, OwnFile file)
    {
        string path = PathOf(physicalDirectory, file);
        return File.Exists(path) ? Read(path) : null;
    }

    /// <summary>The text at the path. While it is read, <see cref="Write"/> may still replace it: the reading goes on with the old file.</summary>
    internal static string Read(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Replaces the file, or makes it, in one step (what is read meanwhile is the old file or the new one, never half of it). The text is not
    /// checked here. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> if it can't be written.
    /// </summary>
    public void Write(string physicalDirectory, OwnFile file, string text)
    {
        string path = PathOf(physicalDirectory, file);
        // Written into the app's data of its location (the root or a bridge), where no listing shows it, and put in place of the file (same
        // volume, so it is a rename). File.Replace rather than a move over it: only it replaces a file on Windows that is being read (by a
        // reader that allows that, as Read does), but it needs a file to replace, so a directory's first one is moved in.
        // (The temporary file goes where the file is: for an archived folder that is outside its unzipped copy, whose data is zipped)
        string temp = Path.Combine(locations.TempDirectoryFor(Path.GetDirectoryName(path)!, "config"), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        File.WriteAllText(temp, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        try
        {
            if (File.Exists(path))
                File.Replace(temp, path, destinationBackupFileName: null);
            else
                File.Move(temp, path);
        }
        finally
        {
            // Left behind only if it wasn't put in place
            File.Delete(temp);
        }
        Index.Add(IndexedDirectoryOf(physicalDirectory), file);
        Changed();
    }

    public void Delete(string physicalDirectory, OwnFile file)
    {
        File.Delete(PathOf(physicalDirectory, file));
        Index.Remove(IndexedDirectoryOf(physicalDirectory), file);
        Changed();
    }

    /// <summary>
    /// Walks the location for the files and puts them in the index, which from then on is the truth for it. Null (and the location is looked at
    /// on disk each time) if it can't be walked completely.
    /// </summary>
    internal List<FileInfo>? WalkLocation(EntryLocation location)
    {
        long changesBefore = Index.Changes;
        List<FileInfo> found;
        try
        {
            found = OwnFileIndex.Walk(location.PhysicalPath, isLocationRoot: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not look through {location} for its configurations; they are looked for on disk each time",
                location.PhysicalPath);
            Index.SetWalked(location.PhysicalPath, walked: false);
            return null;
        }

        // (What the app changed meanwhile was told to the index: what the walk didn't see yet is in it already, and is kept)
        if (Index.Changes == changesBefore)
            Index.Replace(location.PhysicalPath, found);
        else
            Index.Add(found);
        Index.SetWalked(location.PhysicalPath, walked: true);
        return found;
    }

    /// <summary>What is at and below the (normalized) path changed: it is looked through again.</summary>
    internal void TreeChanged(string path)
    {
        if (!Index.Knows(path))
            return;
        try
        {
            Index.Replace(path, Directory.Exists(path) ? OwnFileIndex.Walk(path, isLocationRoot: false) : []);
            Changed();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What is in it can't be known for certain any more: its location is looked at on disk until the next rescan
            logger.LogWarning(e, "Could not look through {path} for its configurations", path);
            if (locations.LocationOf(path) is { } location)
                Index.SetWalked(location.PhysicalPath, walked: false);
        }
    }

    /// <summary>The directory was renamed or moved (both paths normalized), and nothing else changed.</summary>
    internal void TreeMoved(string from, string to)
    {
        if (Index.Knows(from) && Index.Knows(to))
            Index.Move(from, to);
        else
        {
            Index.Forget(from);
            TreeChanged(to);
        }
        Changed(); // (only now does the index have them where they are)
    }

    /// <summary>The location was unmounted: nothing is known of it any more.</summary>
    internal void LocationUnmounted(EntryLocation location)
    {
        Index.Forget(location.PhysicalPath);
        Index.SetWalked(location.PhysicalPath, walked: false);
        Changed();
    }
}
