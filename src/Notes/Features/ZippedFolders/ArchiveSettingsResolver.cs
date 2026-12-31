using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>What <see cref="ArchiveSettingsResolver.Resolve"/> found.</summary>
/// <param name="Settings">The settings the folder is archived with now, or null if it isn't archived.</param>
/// <param name="IsCertain">
/// False if a configuration that decides it isn't valid: then it can't be told, and nothing may be done about it (above all, archiving is never
/// taken as turned off).
/// </param>
/// <param name="SettingsFolder">
/// The folder whose configuration gives the settings (physical): the folder itself, or the <c>onLowestLevel</c> folder above. Its password is
/// what an encrypted archive is encrypted with. Null if it isn't archived.
/// </param>
public readonly record struct ResolvedArchive(ArchiveSettings? Settings, bool IsCertain, string? SettingsFolder = null);

/// <summary>
/// Whether a folder is archived, and how, from the configurations: its own <c>archive</c> (enabled, and not <c>onLowestLevel</c>), or, if it
/// sets none (or null), that of the nearest folder above that sets one, if that one says <c>onLowestLevel</c>. Below such a folder, a folder is
/// archived with its settings if it is the lowest level (<see cref="IsLowestLevel"/>) and no folder between them is, or if it is archived on disk
/// already: once archived, it stays so (but see <see cref="GivesWay"/>). <c>{ "enabled": false }</c> on a folder between cuts it off. The search doesn't go above a bridge, nor reach into one from above.
/// </summary>
public sealed partial class ArchiveSettingsResolver(FolderConfigStore configs, EntryLocations locations)
{
    /// <summary>The settings the folder (its physical path, or that of its unzipped copy) is archived with now, or null.</summary>
    public ArchiveSettings? SettingsOf(string physicalDirectory)
        => Resolve(physicalDirectory).Settings;

    public ResolvedArchive Resolve(string physicalDirectory)
    {
        string folder = OuterOf(physicalDirectory);
        FolderConfigState own = configs.Get(folder);
        if (own.IsInvalid)
            return new ResolvedArchive(null, IsCertain: false);
        if (own.Config?.OwnArchive is { } set)
            return set.Enabled && !set.OnLowestLevel
                ? new ResolvedArchive(set, IsCertain: true, folder)
                : new ResolvedArchive(null, IsCertain: true);

        // The nearest folder above that says something; the ones on the way don't
        ArchiveSettings? lowestLevel = null;
        string? lowestLevelFolder = null;
        List<string> between = [];
        for (string? up = IsLocationRoot(folder) ? null : locations.ParentOf(folder); up is not null;
             up = IsLocationRoot(up) ? null : locations.ParentOf(up))
        {
            FolderConfigState state = configs.Get(up);
            if (state.IsInvalid)
                return new ResolvedArchive(null, IsCertain: false);
            if (state.Config?.OwnArchive is { } above)
            {
                if (above.Enabled && above.OnLowestLevel)
                    (lowestLevel, lowestLevelFolder) = (above, OuterOf(up));
                break;
            }
            between.Add(up);
        }
        if (lowestLevel is null)
            return new ResolvedArchive(null, IsCertain: true);

        ArchiveSettings inherited = lowestLevel with { OnLowestLevel = false };
        if (IsArchivedOnDisk(folder))
            return new ResolvedArchive(inherited, IsCertain: true, lowestLevelFolder);
        // (One on the way that is archived, or is to be, holds this one in its archive)
        bool isLowest = IsLowestLevel(folder) && !between.Any(above => IsArchivedOnDisk(OuterOf(above)) || IsLowestLevel(above));
        return isLowest ? new ResolvedArchive(inherited, IsCertain: true, lowestLevelFolder) : new ResolvedArchive(null, IsCertain: true);
    }

    /// <summary>
    /// Whether an <c>onLowestLevel</c> folder decides for the directory (physical): the nearest folder at or above it that sets <c>archive</c>
    /// is one. Only then can a change in it (a new file) make it, or a folder in it, one to archive.
    /// </summary>
    public bool IsBelowLowestLevel(string physicalDirectory)
    {
        for (string? up = OuterOf(physicalDirectory); up is not null; up = IsLocationRoot(up) ? null : locations.ParentOf(up))
            if (configs.Get(up).Config?.OwnArchive is { } set)
                return set is { Enabled: true, OnLowestLevel: true };
        return false;
    }

    /// <summary>
    /// Whether the folder (its physical path) is archived on disk now: its unzipped copy is mounted, or it has an archive (whose name is
    /// reserved: no user's file has it), or an unzipped copy (before it is mounted at the start, or before it is first zipped).
    /// </summary>
    public bool IsArchivedOnDisk(string folderPath)
        // (The root and a bridge never are: "their copy" would be the folder of all copies. A directory of the copies that is only on the way
        // to those of folders inside this one isn't its copy: this one then holds those folders)
        => !IsLocationRoot(folderPath)
           && (locations.ShownEntriesIn(folderPath)?.Any(entry => entry is FileInfo && ArchivedFolder.IsArchiveFileName(entry.Name)) == true
               || locations.UnzippedArchives.Any(archive => string.Equals(archive.MountPath, Normalize(folderPath), StringComparison.OrdinalIgnoreCase))
               || ArchivedFolder.ArchivePathsIn(folderPath).Any(File.Exists)
               || (Directory.Exists(UnzippedDirectoryOf(folderPath)) && HoldsOnlyItsOwnOrIsMoving(folderPath)));

    /// <summary>
    /// Whether the folder holds nothing but its settings and archive: what is left of an archived folder whose contents are its copy.
    /// </summary>
    public static bool HoldsOnlyItsOwn(string folderPath)
        => Directory.EnumerateFileSystemEntries(folderPath).Select(Path.GetFileName).All(name =>
            OwnFile.IsOwnFile(name) || ArchivedFolder.IsArchiveFileName(name!));

    /// <summary>The same, for asking while the folder may be archived: it isn't there for the moment in which its contents become its copy.</summary>
    private static bool HoldsOnlyItsOwnOrIsMoving(string folderPath)
    {
        try
        {
            return HoldsOnlyItsOwn(folderPath);
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
    }

    /// <summary>Where the folder's unzipped copy is (whether or not it is there): in the data of the location it is in.</summary>
    public string UnzippedDirectoryOf(string folderPath)
    {
        string folder = Normalize(folderPath);
        EntryLocation location = locations.LocationOf(folder) ?? locations.Root;
        return Path.Combine(location.DataDirectory, "temp", ArchivedFolders.UnzippedKind, Path.GetRelativePath(location.PhysicalPath, folder));
    }

    /// <summary>Whether the directory (physical) holds a file of its own, other than its settings (and an archive).</summary>
    public static bool HoldsFiles(string physicalDirectory)
    {
        try
        {
            return Directory.EnumerateFiles(physicalDirectory, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true })
                .Select(Path.GetFileName)
                .Any(name => !OwnFile.IsOwnFile(name) && !ArchivedFolder.IsArchiveFileName(name!));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The archived folder whose unzipped copy the path is, or the path itself.</summary>
    private string OuterOf(string physicalPath)
        => locations.BridgeOf(physicalPath) is { IsArchive: true } archive ? archive.MountPath! : Normalize(physicalPath);

    /// <summary>Whether it is the root or a bridge (not an unzipped archived folder, which stands for its folder).</summary>
    public bool IsLocationRoot(string physicalPath)
        => locations.All.Any(location => !location.IsArchive
                                         && string.Equals(location.PhysicalPath, Normalize(physicalPath), StringComparison.OrdinalIgnoreCase));
}
