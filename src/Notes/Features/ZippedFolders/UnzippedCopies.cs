using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Mounts the unzipped copy of an archived folder where the folder is (<see cref="EntryLocations.MountArchive"/>), with its history, and takes it
/// away again, also when it was deleted on the server.
/// </summary>
public sealed class UnzippedCopies(EntryLocations locations, FolderConfigStore configs, HistoryService history, ArchivedFolders archives,
    TimeProvider time, ILogger<UnzippedCopies> logger)
{
    internal EntryLocation Mount(string folderPath, string unzippedPath, FolderState state)
    {
        // Without a record (a copy made from the folder itself, or by an earlier version; zipping it was stopped while the archive was replaced):
        // it stands for the archives that are there now
        if (!KnownArchives.AreRecordedIn(unzippedPath))
            KnownArchives.Record(unzippedPath, KnownArchives.In(folderPath));
        EntryLocation location = locations.MountArchive(folderPath, unzippedPath,
            keepsHistory: (locations.LocationOf(folderPath) ?? locations.Root).KeepsHistory);
        configs.LocationMounted(location);
        history.ArchiveUnzipped(location);
        Interlocked.Exchange(ref state.LastUsedTicks, time.GetUtcNow().UtcTicks);
        logger.LogInformation("Unzipped the archived folder /{folder}", location.VirtualPath);
        return location;
    }

    /// <summary>Takes the copy away from where it is mounted, with those unzipped inside it. Its history is closed first.</summary>
    /// <param name="commitsHistory">Whether what is pending in its history is committed first (not worth it if it is deleted).</param>
    internal void Unmount(EntryLocation mounted, bool commitsHistory = true)
    {
        history.ArchiveZipping(mounted, commitsHistory);
        // (The innermost first)
        foreach (EntryLocation unmounted in archives.UnzippedInside(mounted).Append(mounted))
        {
            locations.UnmountArchive(unmounted);
            configs.LocationUnmounted(unmounted);
        }
    }

    /// <summary>
    /// Whether the unzipped copy was deleted on the server. It may be there again, as the history makes its repository anew where it was: a copy
    /// without its record (<see cref="KnownArchives"/>) that holds nothing isn't the one that was unzipped, and must never replace the archive.
    /// (One that was emptied on the site still has its record.)
    /// </summary>
    internal static bool IsLost(string folder, string copy)
    {
        if (!Directory.Exists(copy))
            return true;
        return !KnownArchives.AreRecordedIn(copy) && ArchivedFolders.ArchiveFileOf(folder) is not null
            && Directory.EnumerateFileSystemEntries(copy).All(entry => Path.GetFileName(entry) == PathService.ReservedName)
            && !Directory.Exists(Path.Combine(copy, PathService.ReservedName, "temp", ArchivedFolders.UnzippedKind));
    }

    /// <summary>
    /// The unzipped copy of the folder was deleted on the server: the folder is a zipped one again, as its archive has it. (What was changed
    /// since that was written is lost, which is told until an admin confirms it.)
    /// </summary>
    internal void UnmountLostCopy(string folder, EntryLocation lost, FolderState state)
    {
        Unmount(lost);
        TakeAwayLostCopy(folder, lost.PhysicalPath, state);
        state.LastFailure = null;
    }

    /// <summary>What the app itself made anew where the copy was goes, so that the archive can be unzipped there again.</summary>
    internal void TakeAwayLostCopy(string folder, string copy, FolderState state)
    {
        logger.LogError("The unzipped copy of {folder} is gone: its archive counts again, without what was changed since it was written", folder);
        SetHistoryAside(locations.LocationOf(folder) ?? locations.Root, folder, Path.Combine(copy, PathService.ReservedName));
        if (Directory.Exists(copy))
            DiskEntries.Delete(copy);
        state.LostItsCopy = true;
    }

    /// <summary>
    /// The archives in the folder that its mounted copy doesn't stand for. Without its record, which it had when it was mounted, something was
    /// deleted in it on the server: then it stands for none of them.
    /// </summary>
    internal static List<ArchiveStamp> UnknownArchives(string folder, string copy)
        => KnownArchives.AreRecordedIn(copy) ? KnownArchives.UnknownIn(folder, copy) : KnownArchives.In(folder);

    /// <summary>The names of the archives in the folder (physical) that its unzipped copy was made from, which go if another one is kept.</summary>
    public List<string> ArchivesOfCopy(string folder)
        => archives.MountedAt(folder) is { } mounted
            ? [.. KnownArchives.In(folder).Except(UnknownArchives(folder, mounted.PhysicalPath)).Select(archive => archive.Name)]
            : [];

    /// <summary>In the data of a location (<c>_</c>): the histories of folders that were archived, set aside when it was turned off.</summary>
    public const string ArchivedHistoryName = "archived-history";

    /// <summary>Moves the folder's own history, if there is one in <paramref name="data"/>, to where those of folders no longer archived are.</summary>
    internal void SetHistoryAside(EntryLocation location, string folder, string data)
    {
        string ownHistory = Path.Combine(data, "history");
        if (Directory.Exists(ownHistory))
        {
            string aside = Path.Combine(location.DataDirectory, ArchivedHistoryName, Path.GetRelativePath(location.PhysicalPath, folder),
                time.GetUtcNow().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
            if (Directory.Exists(aside))
                aside += "-" + Guid.NewGuid().ToString("N")[..8];
            _ = Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
            Directory.Move(ownHistory, aside);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(aside)!);
            logger.LogInformation("The history of /{folder} from while it was archived is kept at {aside}", locations.ToVirtualPath(folder), aside);
        }
    }
}
