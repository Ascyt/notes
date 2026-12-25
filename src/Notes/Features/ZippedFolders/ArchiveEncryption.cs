using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Unzips and zips the folders that a change of encryption is about: turned on or off, another password, or locked by the lock button.
/// </summary>
public sealed class ArchiveEncryption(EntryLocations locations, FolderConfigStore configs, ArchiveSettingsResolver resolver,
    ArchivedFolders archives, FolderPasswords folderPasswords, FolderUnzipper unzipper, FolderZipper zipper,
    ILogger<ArchiveEncryption> logger, StorageOperations? operations = null)
{
    /// <summary>
    /// The folders that have an archive now (zipped, or about to be turned on) which <paramref name="settings"/> of the folder (physical)
    /// would be for: the folder itself, or, with <c>onLowestLevel</c>, those below it whose configurations leave it to the ones above.
    /// </summary>
    public List<string> ZippedFoldersOf(string folderPath, ArchiveSettings? settings)
    {
        string folder = Normalize(folderPath);
        if (settings is not { Enabled: true })
            return [];
        if (!settings.OnLowestLevel)
            return archives.MountedAt(folder) is null && ArchivedFolders.ArchiveFileOf(folder) is not null ? [folder] : [];
        return [.. archives.DirectoriesBelow(folder).Zipped.Where(LeavesItToAbove)];

        bool LeavesItToAbove(string zipped)
        {
            for (string? up = zipped; up is not null && !IsSame(archives.OuterOf(up), folder); up = locations.ParentOf(up))
                if (configs.Get(up) is { IsInvalid: true } or { Config.OwnArchive: not null })
                    return false;
            return true;
        }
    }

    /// <summary>
    /// Unzips the folder (physical) and the folders below it whose archives are encrypted with its password, which the app knows (see
    /// <see cref="ArchivePasswords"/>): before encryption is turned off, or the password changed, as those archives can't be opened any more
    /// once the configuration says otherwise. Also those that come to light in the ones it unzips. Whether all of them are unzipped now.
    /// </summary>
    /// <param name="keepsZipped">The folders that needn't be (their archive is one that can be opened afterwards too).</param>
    public async Task<bool> UnzipEncryptedAsync(string folderPath, Func<string, bool>? keepsZipped = null)
    {
        if (operations is { AreSwitchedOn: false })
            return false;
        string passwordFolder = Normalize(folderPath);
        for (int round = 0; round < 8; round++)
        {
            List<string> encrypted = [.. new[] { passwordFolder }.Concat(archives.DirectoriesBelow(folderPath).Zipped)
                .Where(folder => archives.MountedAt(folder) is null && ArchivedFolders.ArchiveFileOf(folder) is not null
                                 // (One with a password of its own is opened with that one, before and after)
                                 && resolver.Resolve(folder).SettingsFolder is { } settingsFolder && IsSame(settingsFolder, passwordFolder)
                                 && folderPasswords.IsArchiveEncrypted(folder) && keepsZipped?.Invoke(folder) != true)];
            if (encrypted.Count == 0)
                return true;
            using OperationBatch? batch = operations?.BeginBatch(OperationKind.Unzipping, encrypted.Select(folder => new BatchItem(folder)));
            foreach (string folder in encrypted)
                if (await unzipper.UnzipInAsync(folder, new OperationContext(Batch: batch)) is { } failure)
                {
                    logger.LogWarning("Could not unzip the encrypted folder {folder}: {failure}", folder, failure);
                    return false;
                }
        }
        return false;
    }

    /// <summary>
    /// Zips, in the background, the unzipped encrypted folders that the passwords of <paramref name="passwordFolders"/> encrypt (the lock
    /// button: what was unlocked is locked away, encrypted, at once). One that is in use is zipped once it isn't. (While storage operations are
    /// switched off, they stay unzipped, and are left to the job that zips idle ones.)
    /// </summary>
    public void ZipEncryptedInBackground(IReadOnlyCollection<string> passwordFolders)
    {
        if (operations is { AreSwitchedOn: false })
            return;
        List<string> folders = [.. archives.UnzippedFolders().Where(folder => resolver.Resolve(folder) is { Settings.Encrypted: true } resolved
                                                                     && passwordFolders.Any(passwordFolder => IsSame(passwordFolder, resolved.SettingsFolder!)))];
        if (folders.Count == 0)
            return;
        // (Begun here, not in the background: who started it is the user of this request)
        OperationBatch? batch = operations?.BeginBatch(OperationKind.Zipping, folders.Select(folder => new BatchItem(folder)));
        _ = Task.Run(async () =>
        {
            using IDisposable? ending = batch;
            foreach (string folder in folders)
            {
                try
                {
                    if (!await zipper.ZipAsync(folder, stopsWhenOpened: true, context: new OperationContext(Batch: batch)))
                        logger.LogInformation("The encrypted folder {folder} stays unzipped for now: it is in use, or was opened", folder);
                }
                catch (Exception e)
                {
                    logger.LogError(e, "Zipping the encrypted folder {folder} failed; it stays unzipped", folder);
                }
            }
        });
    }

    /// <summary>
    /// Unzips and zips again, now, in the background, the folder (physical) and the folders below whose settings say encrypted and that are
    /// zipped in an archive that isn't: after encryption was turned on, so that it doesn't stay on disk (it is overwritten when the new one
    /// takes its place). One that is unzipped is encrypted the next time it is zipped, its old archive overwritten then.
    /// </summary>
    public void ReencryptInBackground(string folderPath)
    {
        List<string> folders = [.. new[] { Normalize(folderPath) }.Concat(archives.DirectoriesBelow(folderPath).Zipped)
            .Where(folder => resolver.SettingsOf(folder) is { Encrypted: true } && archives.MountedAt(folder) is null
                             && ArchivedFolders.ArchiveFileOf(folder) is { } archive && !ArchiveReading.IsEncrypted(archive, archives.FolderOf(folder).Format))];
        if (folders.Count == 0)
            return;
        // (Each is unzipped, then zipped: how the last of the two ended is what is told)
        OperationBatch? batch = operations?.BeginBatch(OperationKind.Zipping, folders.Select(folder => new BatchItem(folder)));
        OperationContext context = new(Batch: batch);
        _ = Task.Run(async () =>
        {
            using IDisposable? ending = batch;
            foreach (string folder in folders)
            {
                try
                {
                    if (await unzipper.UnzipInAsync(folder, context) is { } failure)
                    {
                        logger.LogWarning("Could not unzip {folder} to encrypt it: {failure}", folder, failure);
                        continue;
                    }
                    if (!await zipper.ZipAsync(folder, stopsWhenOpened: true, context: context))
                        logger.LogInformation("{folder} is encrypted the next time it is zipped: it is in use now", folder);
                }
                catch (Exception e)
                {
                    // (Nobody awaits this)
                    logger.LogError(e, "Encrypting {folder} failed; it is encrypted the next time it is zipped", folder);
                }
            }
        });
    }
}
