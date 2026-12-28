using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Which password the archive of a folder is encrypted with, and whether it is known now (<see cref="ArchivePasswords"/> keeps those that are).
/// </summary>
public sealed class FolderPasswords(EntryLocations locations, FolderConfigStore configs, ArchiveSettingsResolver resolver,
    ArchivePasswords passwords, ArchivedFolders archives)
{
    /// <summary>Whether the folder's archive needs a password (a damaged one may count as such).</summary>
    public bool IsArchiveEncrypted(string folderPath)
        => archives.FolderOf(folderPath) is var folder && ArchiveReading.IsEncrypted(folder.ArchivePath, folder.Format);

    /// <summary>Whether the password opens the folder's archive (<see cref="ArchiveReading.OpensWith"/>).</summary>
    public bool ArchiveOpensWith(string folderPath, string password)
        => archives.FolderOf(folderPath) is var folder && ArchiveReading.OpensWith(folder.ArchivePath, folder.Format, password);

    /// <summary>Whether the archive opens as it is, or with the password that is right for the folder, as far as can be told without unpacking it.</summary>
    internal bool CanBeOpened(string folder, string archivePath)
    {
        ArchiveFormat format = archives.FolderOf(folder, archivePath).Format;
        return ArchiveReading.IsEncryptedIfReadable(archivePath, format) == false
               || (passwords.PasswordOf(resolver.Resolve(folder).SettingsFolder ?? folder) is { } password
                   && ArchiveReading.OpensWith(archivePath, format, password));
    }

    /// <summary>The hash of the password that the folder's archive is encrypted with, as the configurations say now.</summary>
    internal string? PasswordHashFor(string folder)
        => configs.Get(resolver.Resolve(folder).SettingsFolder ?? folder).Config?.PasswordHash;

    /// <summary>
    /// The password that an unzipped encrypted folder at or below the entries (physical paths, as requests have them) needs to be zipped and
    /// that the app doesn't know (nobody unlocked it since the app started, or since it was zipped), or null. Before what moves, deletes or
    /// renames them zips them: whoever asked is asked for it.
    /// </summary>
    public Protection? UnknownPasswordToZipAtOrBelow(IEnumerable<string> physicalPaths)
    {
        foreach (EntryLocation archive in locations.UnzippedArchives)
        {
            if (!physicalPaths.Any(path => locations.IsSameOrInside(archive.PhysicalPath, path)))
                continue;
            ResolvedArchive resolved = resolver.Resolve(archive.MountPath!);
            if (resolved.Settings is not { Encrypted: true })
                continue;
            string passwordFolder = resolved.SettingsFolder ?? Normalize(archive.MountPath!);
            if (passwords.PasswordOf(passwordFolder) is null && configs.Get(passwordFolder).Config?.PasswordHash is { } hash)
                return new Protection(passwordFolder, hash);
        }
        return null;
    }

    /// <summary>
    /// The folders whose password may have encrypted the folder's archive: the folder itself, and the folders above (an <c>onLowestLevel</c>
    /// one), nearest first. (Turned off, the configurations no longer say which.)
    /// </summary>
    internal IEnumerable<string> EncryptionPasswordFolders(string folder)
    {
        for (string? up = folder; up is not null; up = archives.IsLocation(up) ? null : locations.ParentOf(up))
            yield return archives.OuterOf(up);
    }

    /// <summary>
    /// The password an encrypted archive of the folder is unzipped with when it is turned off: of the folder that set it up (its own, or the
    /// <c>onLowestLevel</c> one above that archived it, as the configurations said then; the folder's own is tried if that one says nothing now).
    /// </summary>
    /// <exception cref="IOException">If the archive is encrypted and the password isn't known: nothing is changed then.</exception>
    internal string? PasswordToUnzip(string folder, ArchivedFolder archived)
    {
        if (!ArchiveReading.IsEncrypted(archived.ArchivePath, archived.Format))
            return null;
        return EncryptionPasswordFolders(folder).Select(passwords.PasswordOf).FirstOrDefault(known => known is not null)
               ?? throw new IOException($"{archived.ArchivePath} is encrypted, and the password to open it isn't known: unlock it first.");
    }

    /// <summary>The password that the archive of the folder (as the configurations say now) is opened with, or null if it isn't encrypted.</summary>
    /// <exception cref="ArchivePasswordNeededException">If nobody unlocked it since the app started, or since it was zipped.</exception>
    /// <exception cref="ArchiveUnreadableException">
    /// If no password can help: the archive is damaged, or the folder has none. Also if its archiving is turned off and the password isn't known:
    /// nobody is asked for it then, as it isn't kept for a folder that isn't archived (an admin types it, <see cref="Problems.ProblemSolver"/>).
    /// </exception>
    internal string? PasswordToOpen(string folder, ArchivedFolder archived)
    {
        if (!ArchiveReading.IsEncrypted(archived.ArchivePath, archived.Format))
            return null;
        if (!archives.IsArchived(folder))
            return EncryptionPasswordFolders(Normalize(folder)).Select(passwords.PasswordOf).FirstOrDefault(password => password is not null)
                   ?? throw new ArchiveUnreadableException($"The archive of {folder}, which isn't to be archived any more, is encrypted, and its password isn't known.");
        string passwordFolder = resolver.Resolve(folder).SettingsFolder ?? Normalize(folder);
        if (passwords.PasswordOf(passwordFolder) is { } known)
            return known;
        if (configs.Get(passwordFolder).Config?.PasswordHash is not { } hash || ArchiveReading.HasDamagedIndex(archived.ArchivePath, archived.Format))
            throw new ArchiveUnreadableException($"The archive of {folder} is damaged, or it is encrypted and the folder has no password.");
        throw new ArchivePasswordNeededException(new Protection(passwordFolder, hash));
    }

    /// <summary>
    /// Forgets the password of the folder (that sets up encrypted archives) once no unzipped folder needs it to be zipped again: it is only
    /// in memory while it has to be.
    /// </summary>
    internal void ForgetPasswordIfUnneeded(string passwordFolder)
    {
        bool stillNeeded = archives.UnzippedFolders().Any(folder => resolver.Resolve(folder) is { Settings.Encrypted: true } resolved
                                                           && IsSame(resolved.SettingsFolder!, passwordFolder));
        if (!stillNeeded)
            passwords.Forget(passwordFolder);
    }
}
