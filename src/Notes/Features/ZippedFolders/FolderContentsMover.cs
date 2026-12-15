using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Puts what was in an archived folder back into the folder itself, entry by entry, so that a crash in the middle is finished at the next start:
/// a marker names the folder, and what is next to the marker is what the folder holds, until all of it is in place.
/// </summary>
public sealed class FolderContentsMover(EntryLocations locations, FolderConfigStore configs, UnzippedCopies copies,
    ILogger<FolderContentsMover> logger)
{
    /// <summary>In the work directory (<c>_/temp/zipping</c>): the copies of folders being turned off, each with a marker naming the folder.</summary>
    private const string TurningOffKind = "turning-off";

    internal const string MarkerExtension = ".target";

    /// <summary>Of a marker for which a name that is taken in the folder gets a number (<see cref="ProblemSolver.UnzipIntoPlaceAsync"/>).</summary>
    internal const string NumberedMarkerExtension = ".target-numbered";

    /// <summary>
    /// Writes the marker that names the folder. Once there is something at <c>Staging</c> next to it, that is what the folder holds, which is
    /// put into it at the next start if the app stops before that is done.
    /// </summary>
    internal static (string Staging, string Marker) MarkTurningOff(EntryLocation location, string folder, ArchivedFolder archived, string extension)
    {
        string work = Path.Combine(archived.WorkDirectory, TurningOffKind);
        _ = Directory.CreateDirectory(work);
        string staging = Path.Combine(work, Guid.NewGuid().ToString("N"));
        string marker = staging + extension;
        // (Relative to its location, which may be mounted elsewhere at the next start)
        File.WriteAllText(marker, Path.GetRelativePath(location.PhysicalPath, folder));
        DurableFiles.FlushFile(marker);
        DurableFiles.FlushDirectory(work);
        return (staging, marker);
    }

    /// <summary>
    /// Moves everything in <paramref name="staging"/> but the app's data (<c>_</c>) into the folder. If one can't be (a file open on the
    /// server, or one of its name that came meanwhile), those that were are moved back, and the result is false.
    /// </summary>
    /// <param name="numbersTaken">Whether one whose name is taken gets a number (<see cref="FreePathIn"/>).</param>
    /// <param name="work">Told how many there are, and each that was moved.</param>
    /// <exception cref="IOException">If one can't even be moved back: what is in staging counts, and is moved at the next start.</exception>
    internal bool TryMoveInto(string folder, string staging, bool numbersTaken, WorkProgress? work = null)
    {
        _ = Directory.CreateDirectory(folder);
        List<(string Name, string Target)> moved = [];
        try
        {
            List<string> names = [.. Directory.EnumerateFileSystemEntries(staging).Select(path => Path.GetFileName(path))
                .Where(name => name != PathService.ReservedName)];
            work?.SetTotal(names.Count);
            foreach (string name in names)
            {
                string source = Path.Combine(staging, name);
                string target = numbersTaken ? FreePathIn(folder, name, Directory.Exists(source)) : Path.Combine(folder, name);
                Move(source, target);
                moved.Add((name, target));
                work?.Add(files: 1);
            }
            DurableFiles.FlushDirectory(folder);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not put what is in the archived folder {folder} back into it; what was put back is taken out again", folder);
            foreach ((string name, string target) in moved)
                Move(target, Path.Combine(staging, name));
            return false;
        }

        static void Move(string source, string target)
        {
            if (Path.Exists(target))
                throw new IOException($"{target} is there already.");
            if (Directory.Exists(source))
                Directory.Move(source, target);
            else
                File.Move(source, target);
        }
    }

    /// <summary>
    /// The path in the directory for an entry of the name: with the next free number (<c>photo (1).jpg</c>) if it is taken. The app's own names
    /// count as taken: nothing put there becomes its data, or a configuration.
    /// </summary>
    internal string FreePathIn(string directory, string name, bool isDirectory)
    {
        bool isOwn = string.Equals(name, PathService.ReservedName, StringComparison.OrdinalIgnoreCase) || NextToArchive.IsItsOwn(name);
        string extension = isDirectory ? "" : Path.GetExtension(name);
        string stem = name[..^extension.Length];
        string path = Path.Combine(directory, name);
        for (int number = 1; isOwn || !locations.IsFree(path); number++)
            (path, isOwn) = (Path.Combine(directory, $"{stem} ({number}){extension}"), false);
        return path;
    }

    /// <summary>
    /// Once everything in the folder's copy is moved into it (<see cref="TryMoveInto"/>): its archive is deleted and its own history set aside;
    /// then the staging directory and the marker go. Each step may have happened already (after a crash).
    /// </summary>
    internal void FinishTurningOff(EntryLocation location, string folder, string staging, string marker)
    {
        // (One that isn't what this copy was unzipped from was put there meanwhile: it stays, as an archive in an ordinary folder)
        HashSet<string> unknown = [.. KnownArchives.UnknownIn(folder, staging).Select(archive => Path.Combine(folder, archive.Name))];
        foreach (string archive in ArchivedFolder.ArchivePathsIn(folder).SelectMany(path => new[] { path, path + ".new" })
                     .Where(path => File.Exists(path) && !unknown.Contains(path)))
            File.Delete(archive);
        DurableFiles.FlushDirectory(folder);

        // Its own history can't be part of the history around it (a repository inside another one's work tree): set aside, never deleted
        string data = Path.Combine(staging, PathService.ReservedName);
        copies.SetHistoryAside(location, folder, data);
        // What else is in its _ is the work of zipping and unzipping inside it (temp): never needed
        if (Directory.Exists(data))
            DiskEntries.Delete(data);

        // (What was in its copy is in it again)
        configs.TreeChanged(folder);
        Directory.Delete(staging);
        File.Delete(marker);
        DurableFiles.FlushDirectory(Path.GetDirectoryName(marker)!);
    }

    /// <summary>Finishes turning off what the app was turning off when it stopped (the markers of the location's work directory).</summary>
    internal void RecoverTurningOff(EntryLocation location)
    {
        string work = Path.Combine(location.DataDirectory, "temp", ArchivedFolders.ZippingKind, TurningOffKind);
        if (!Directory.Exists(work))
            return;
        foreach (string marker in Directory.EnumerateFiles(work)
                     .Where(file => Path.GetExtension(file) is MarkerExtension or NumberedMarkerExtension).ToList())
        {
            string staging = Path.ChangeExtension(marker, null);
            if (!Directory.Exists(staging))
            {
                // Stopped before the copy was moved there: nothing changed, and turning it off is tried again (ReconcileAsync)
                File.Delete(marker);
                continue;
            }
            string folder = Path.GetFullPath(Path.Combine(location.PhysicalPath, File.ReadAllText(marker).Trim()));
            logger.LogWarning("Archiving of {folder} was being turned off when the app stopped; it is finished now", folder);
            try
            {
                if (!TryMoveInto(folder, staging, numbersTaken: Path.GetExtension(marker) == NumberedMarkerExtension))
                    throw new IOException($"What is in {staging} can't be moved into {folder}.");
                FinishTurningOff(location, folder, staging, marker);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "Could not finish turning off archiving of {folder}; what is left of it is in {staging}", folder, staging);
            }
        }
    }
}
