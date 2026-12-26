using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

// Which folder below an onLowestLevel one is the lowest level: one that contains archived folders never is
// (docs/administration/archived-directories.md, Only the lowest directories)
public sealed partial class ArchiveSettingsResolver
{
    /// <summary>
    /// Whether the folder (physical, not archived on disk) is one that an <c>onLowestLevel</c> folder above archives: it holds files, nothing
    /// that is still to be unzipped (which will be a folder), and no archived folder.
    /// </summary>
    private bool IsLowestLevel(string folder)
        => HoldsFiles(folder) && !HoldsUploadToUnzip(folder) && !HoldsArchived(folder);

    // (Whether it is still there: an entry can be left of one deleted on the server)
    private bool HoldsUploadToUnzip(string folder)
        => configs.Get(folder).Config?.Files.Any(file => file.UnzipPending && File.Exists(Path.Combine(folder, file.Name))) == true;

    /// <summary>
    /// Whether the unzipped archived folder (its physical path) was archived around archived folders: it is to be an ordinary one again
    /// (<see cref="GivesWay"/>), and not to be zipped with those in it until then.
    /// </summary>
    public bool IsAroundArchived(string folderPath)
    {
        string folder = Normalize(folderPath);
        return CopyOf(folder) is { } copy
               && Resolve(folder) is { Settings: not null, SettingsFolder: { } settingsFolder } && !IsSame(settingsFolder, folder)
               && HoldsArchived(copy.PhysicalPath, settingsFolder);
    }

    /// <summary>
    /// Whether the archived folder (its physical path) can be an ordinary one again now, as <see cref="IsAroundArchived"/>: once none in it is
    /// unzipped. Turning it off would zip those first, which can take hours that nobody can open it in.
    /// </summary>
    public bool GivesWay(string folderPath)
        => CopyOf(Normalize(folderPath)) is { } copy
           && !locations.UnzippedArchives.Any(archive => IsInside(archive.PhysicalPath, copy.PhysicalPath))
           && IsAroundArchived(folderPath);

    private EntryLocation? CopyOf(string folder)
        => locations.UnzippedArchives.FirstOrDefault(archive => IsSame(archive.MountPath!, folder));

    /// <summary>
    /// Whether files directly in the directory (physical, as a request has it) aren't encrypted while the directories in it are: an
    /// <c>onLowestLevel</c> folder at or above it encrypts what it archives, and the directory isn't archived as it contains archived ones.
    /// </summary>
    public bool LeavesFilesUnencrypted(string physicalDirectory)
    {
        // (In an archived folder they are in its archive)
        if (locations.BridgeOf(physicalDirectory) is { IsArchive: true })
            return false;
        for (string? up = Normalize(physicalDirectory); up is not null; up = IsLocationRoot(up) ? null : locations.ParentOf(up))
            if (configs.Get(up).Config?.OwnArchive is { } set)
                return set is { Enabled: true, OnLowestLevel: true, Encrypted: true } && HoldsArchived(physicalDirectory);
        return false;
    }

    /// <summary>Whether an archived folder is somewhere in the directory (physical; not in a bridge). Stops at the first one.</summary>
    /// <param name="settingsFolder">Only those archived by the configuration of this folder.</param>
    private bool HoldsArchived(string physicalDirectory, string? settingsFolder = null)
    {
        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        Stack<string> pending = new([physicalDirectory]);
        while (pending.TryPop(out string? directory))
        {
            foreach (string inner in Directory.EnumerateDirectories(directory, "*", options))
            {
                bool isUnzipped = CopyOf(inner) is not null;
                // (The app's own data, and what a bridge hides)
                if ((Path.GetFileName(inner) == PathService.ReservedName && locations.All.Any(location => IsSame(location.PhysicalPath, directory)))
                    || (!isUnzipped && locations.IsHiddenByBridge(inner)))
                    continue;
                if (isUnzipped || IsArchivedOnDisk(inner))
                {
                    ResolvedArchive resolved = Resolve(inner);
                    // (One whose configuration isn't valid may be: nothing is archived around it, nor turned off for it)
                    if (settingsFolder is null
                            ? resolved is { IsCertain: false } or { Settings: not null }
                            : resolved.SettingsFolder is { } its && IsSame(its, settingsFolder))
                        return true;
                }
                pending.Push(inner);
            }
        }
        return false;
    }
}
