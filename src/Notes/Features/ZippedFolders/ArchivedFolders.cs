using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Which folders are archived (<c>"archive": { "enabled": true }</c>, see docs/development/zipped-folders.md), where each one's archive and unzipped
/// copy are, and how it is kept now. Only looks: what changes something is in the classes around it, each with what it does in its name:
/// <list type="bullet">
/// <item><see cref="FolderUses"/>: what uses an unzipped folder, which keeps it from being zipped.</item>
/// <item><see cref="FolderUnzipper"/> and <see cref="FolderZipper"/>: when a folder is unzipped and zipped. How, so that nothing is ever lost, is in
/// <see cref="FolderArchiver"/>.</item>
/// <item><see cref="UnzippedCopyMover"/>: takes unzipped copies along when what they are in is renamed, moved or deleted.</item>
/// <item><see cref="UnzippedCopies"/>: mounts an unzipped copy where its folder is, with its history.</item>
/// <item><see cref="ArchivingSwitch"/>: turns archiving on and off; <see cref="ArchivingReconciler"/>: does so wherever the configurations say it.</item>
/// <item><see cref="ArchivedFolderRecovery"/>: what is done at the start, after a crash.</item>
/// <item><see cref="Problems.FolderProblemFinder"/> and <see cref="Problems.ProblemSolver"/>: what needs attention, and what admins do about it.</item>
/// </list>
/// </summary>
public sealed class ArchivedFolders(EntryLocations locations, ArchiveSettingsResolver resolver, FolderStates states)
{
    public const string UnzippedKind = "unzipped";

    public const string ZippingKind = "zipping";

    /// <summary>
    /// Where the path (physical) is now: in the unzipped copy if it is at or inside an archived folder that is mounted (it was found before the
    /// folder was turned into one, say, by a request that waited for its lock, <see cref="EntryLocks"/>); otherwise the path itself. Without
    /// this, what is written there would end up next to the archive, hidden by the copy.
    /// </summary>
    public string WhereItIsNow(string physicalPath)
    {
        string path = Normalize(physicalPath);
        // (Again for a folder unzipped inside one that was)
        for (bool moved = true; moved;)
        {
            moved = false;
            foreach (EntryLocation archive in locations.UnzippedArchives)
                if (IsSameOrInside(path, archive.MountPath!))
                {
                    path = Normalize(Path.Combine(archive.PhysicalPath, Path.GetRelativePath(archive.MountPath!, path)));
                    moved = true;
                    break;
                }
        }
        return path;
    }

    /// <summary>
    /// Whether the folder (its physical path, or that of its unzipped copy) is archived, as the configurations say now (its own, or an
    /// <c>onLowestLevel</c> one above: <see cref="ArchiveSettingsResolver"/>). One whose archiving was just turned on may not be converted yet.
    /// </summary>
    public bool IsArchived(string physicalDirectory)
        => resolver.SettingsOf(physicalDirectory) is not null;

    /// <summary>Whether the folder (its physical path, or that of its unzipped copy) is archived encrypted, as the configurations say now.</summary>
    public bool IsEncrypted(string physicalDirectory)
        => resolver.SettingsOf(physicalDirectory) is { Encrypted: true };

    /// <inheritdoc cref="ArchiveSettingsResolver.LeavesFilesUnencrypted"/>
    public bool LeavesFilesUnencrypted(string physicalDirectory) => resolver.LeavesFilesUnencrypted(physicalDirectory);

    /// <summary>The unzipped copy mounted for the folder (its physical path), or null if it is zipped (or not archived).</summary>
    public EntryLocation? MountedAt(string folderPath)
        => locations.UnzippedArchives.FirstOrDefault(archive => IsSame(archive.MountPath!, folderPath));

    /// <summary>The archived folder whose unzipped copy the path is, or the path itself.</summary>
    public string OuterOf(string physicalPath)
        => locations.BridgeOf(physicalPath) is { IsArchive: true } archive ? archive.MountPath! : Normalize(physicalPath);

    /// <summary>The archived folders that are unzipped now, by their physical path, the innermost first (the order they are zipped in).</summary>
    public List<string> UnzippedFolders()
        => [.. locations.UnzippedArchives.OrderByDescending(archive => archive.PhysicalPath.Length).Select(archive => archive.MountPath!)];

    /// <summary>Those that are unzipped inside the unzipped folder, the innermost first.</summary>
    internal List<EntryLocation> UnzippedInside(EntryLocation mounted)
        => [.. locations.UnzippedArchives.Where(other => IsInside(other.PhysicalPath, mounted.PhysicalPath))
            .OrderByDescending(other => other.PhysicalPath.Length)];

    /// <summary>
    /// The archive of the folder that is there on disk (<c>_.7z</c> or <c>_.zip</c>; the newer, if the app stopped while its format was
    /// changed), or null.
    /// </summary>
    public static string? ArchiveFileOf(string folderPath)
        => ArchivedFolder.ArchivePathsIn(folderPath).Where(File.Exists).MaxBy(File.GetLastWriteTimeUtc);

    /// <summary>
    /// Whether the folder is archived and zipped now: what is in it has to be unzipped to be seen. Also while it is being written (no longer
    /// mounted), when it may not have an archive yet (the first time): what is in it is then only in its copy, which unzipping it stops the
    /// zipping for, or waits for. And also if its archiving is turned off, until that is done (<see cref="IsStillZipped"/>).
    /// </summary>
    public bool IsZipped(string folderPath)
        // (While its copy is taken along, the same: what needs what is in it waits for the gate, rather than finding it empty)
        => (states.Find(folderPath) is { } state && Volatile.Read(ref state.IsMoving))
           || MountedAt(folderPath) is null
           && (IsArchived(folderPath)
               ? ZipStatusOf(folderPath) is not null || ArchiveFileOf(folderPath) is not null
               : IsStillZipped(folderPath));

    /// <summary>
    /// Whether what is in the folder is in its archive, though the configurations say that it isn't archived (any more): turning it off waits
    /// for its turn, was cancelled, or wasn't begun yet (the configuration was changed on the server). Not one that needs attention
    /// (<see cref="FolderProblemKind.ArchiveNotTurnedOn"/>), which an admin decides about.
    /// </summary>
    private bool IsStillZipped(string folderPath)
        // (The archive first: most directories have none)
        => ArchiveFileOf(folderPath) is not null && !resolver.IsLocationRoot(folderPath)
           && resolver.Resolve(folderPath) is { IsCertain: true, Settings: null } && ArchiveSettingsResolver.HoldsOnlyItsOwn(folderPath)
           && states.Find(folderPath) is not { CouldNotBeTurnedOff: true };

    /// <summary>
    /// How the directory (its physical path, or that of its unzipped copy) is kept now, for the mark after its name; null if it isn't an
    /// archived folder (or one just turned on, not converted yet).
    /// </summary>
    public ArchiveState? ArchiveStateOf(string physicalDirectory)
    {
        string folder = OuterOf(physicalDirectory);
        if (!IsArchived(folder))
            return null;
        // (Also while it waits for what uses it, still mounted, and while it is written, no longer mounted)
        if (ZipStatusOf(folder) is not null)
            return ArchiveState.Zipping;
        if (MountedAt(folder) is not null)
            return ArchiveState.Unzipped;
        return ArchiveFileOf(folder) is not null ? ArchiveState.Zipped : null;
    }

    /// <summary>What the zipping of the folder (its physical path, or that of its unzipped copy) is doing now; null if it isn't zipped now.</summary>
    public WorkStatus? ZipStatusOf(string physicalDirectory)
        => states.Find(OuterOf(physicalDirectory)) is { } state && Volatile.Read(ref state.Zipping) is { } job
            ? job.Work.Status
            : null;

    /// <summary>
    /// Where the folder's archive, its unzipped copy and the work directory of zipping are. The archive is the one it has (the newer, if the
    /// app stopped while the format was changed), or, without one, of the format it is to have.
    /// </summary>
    internal ArchivedFolder FolderOf(string folderPath)
    {
        string folder = Normalize(folderPath);
        string archive = ArchivedFolder.ArchivePathsIn(folder).Where(File.Exists).MaxBy(File.GetLastWriteTimeUtc)
                         ?? Path.Combine(folder, ArchivedFolder.ArchiveFileName(resolver.SettingsOf(folder)?.Format ?? ArchiveFormat.SevenZip));
        return FolderOf(folder, archive);
    }

    /// <summary>As <see cref="FolderOf(string)"/>, with the archive at <paramref name="archivePath"/>.</summary>
    internal ArchivedFolder FolderOf(string folder, string archivePath)
    {
        // In the data of the location the folder is in (for one inside another archived folder: in that one's unzipped copy)
        EntryLocation location = locations.LocationOf(folder) ?? locations.Root;
        return new ArchivedFolder(archivePath, resolver.UnzippedDirectoryOf(folder), Path.Combine(location.DataDirectory, "temp", ZippingKind));
    }

    internal bool IsLocation(string physicalPath)
        => locations.All.Any(location => IsSame(location.PhysicalPath, physicalPath));

    /// <summary>
    /// Whether the directory is an ordinary one that holds an archive besides what is in it: nothing is done with that by itself
    /// (<see cref="FolderProblemKind.ArchiveNotTurnedOn"/>).
    /// </summary>
    internal bool IsOrdinaryWithArchive(string directory)
        => MountedAt(directory) is null && ArchiveFileOf(directory) is not null
           && resolver.Resolve(directory) is { IsCertain: true, Settings: null } && !ArchiveSettingsResolver.HoldsOnlyItsOwn(directory);

    /// <summary>
    /// The archived folders that are the entries (physical paths, as requests have them: an unzipped copy for one that is unzipped) or are
    /// somewhere inside them, also inside those that are unzipped, by the physical path of each folder (where its archive is).
    /// </summary>
    public List<string> ArchivedAtOrBelow(IEnumerable<string> physicalPaths)
    {
        List<string> found = [];
        void Visit(string folder)
        {
            found.Add(folder);
            if (MountedAt(folder) is { } mounted)
                foreach (string inner in ArchivedFoldersIn(mounted.PhysicalPath))
                    Visit(inner);
        }

        foreach (string path in physicalPaths.Where(Directory.Exists))
        {
            string folder = OuterOf(path);
            if (MountedAt(folder) is not null || IsZipped(folder))
                Visit(folder);
            else
                foreach (string inner in ArchivedFoldersIn(path))
                    Visit(inner);
        }
        return [.. found.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The archived folders in the directory (not its own data, nor what a bridge hides or what is inside archived ones).</summary>
    internal List<string> ArchivedFoldersIn(string root)
    {
        List<string> found = [];
        Stack<string> pending = new([root]);
        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        while (pending.TryPop(out string? directory))
        {
            foreach (string inner in Directory.EnumerateDirectories(directory, "*", options))
            {
                // (An archived folder that is unzipped is hidden by its copy too: it is found all the same, its copy is looked into by
                // the callers that need it)
                if ((IsSame(directory, root) && Path.GetFileName(inner) == PathService.ReservedName)
                    || (locations.IsHiddenByBridge(inner) && MountedAt(inner) is null))
                    continue;
                if (IsArchived(inner) || MountedAt(inner) is not null || IsStillZipped(inner))
                    found.Add(inner);
                else
                    pending.Push(inner);
            }
        }
        return found;
    }

    /// <summary>
    /// The directories at and below the directory (physical), as the entries have them, the outermost first, each with whether it is archived on
    /// disk: what is in an unzipped archived folder is looked for in its copy, what is in a zipped one isn't there. Not a bridge, nor the app's
    /// own data.
    /// </summary>
    internal IEnumerable<(string Directory, bool IsArchivedOnDisk)> DirectoriesAtOrBelow(string root)
    {
        Queue<string> pending = new([Normalize(root)]);
        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        while (pending.TryDequeue(out string? directory))
        {
            if (!Directory.Exists(directory))
                continue;
            bool onDisk = resolver.IsArchivedOnDisk(directory) && !IsOrdinaryWithArchive(directory);
            yield return (directory, onDisk);

            // What is in it: in its copy, if it is unzipped; nothing to look at if it is zipped (its contents are in its archive)
            string? contents = MountedAt(directory) is { } copy ? copy.PhysicalPath : onDisk ? null : directory;
            if (contents is null || !Directory.Exists(contents))
                continue;
            foreach (string inner in Directory.EnumerateDirectories(contents, "*", options).Order(StringComparer.OrdinalIgnoreCase))
            {
                // (An unzipped archived folder's own place counts as hidden by it, like a bridge's: it is looked at, a bridge is not)
                if ((Path.GetFileName(inner) == PathService.ReservedName && IsLocation(contents))
                    || (locations.IsHiddenByBridge(inner) && MountedAt(inner) is null) || IsLocation(inner))
                    continue;
                pending.Enqueue(inner);
            }
        }
    }

    /// <summary>
    /// The directories below the folder (physical), as the entries have them: those of an unzipped folder in its copy, none of a zipped one
    /// (they are in its archive), none of a bridge or of the app's own data. Each with the zipped folders it couldn't look into.
    /// </summary>
    public (List<string> Directories, List<string> Zipped) DirectoriesBelow(string folderPath)
    {
        List<string> found = [];
        List<string> zipped = [];
        Stack<string> pending = new([MountedAt(folderPath)?.PhysicalPath ?? Normalize(folderPath)]);
        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        while (pending.TryPop(out string? directory))
        {
            foreach (string inner in Directory.EnumerateDirectories(directory, "*", options))
            {
                if ((Path.GetFileName(inner) == PathService.ReservedName && IsLocation(directory))
                    || (locations.IsHiddenByBridge(inner) && MountedAt(inner) is null) || IsLocation(inner))
                    continue;
                found.Add(inner);
                if (MountedAt(inner) is { } copy)
                    pending.Push(copy.PhysicalPath);
                else if (ArchiveFileOf(inner) is not null && !IsOrdinaryWithArchive(inner))
                    zipped.Add(inner);
                else
                    pending.Push(inner);
            }
        }
        return (found, zipped);
    }
}
