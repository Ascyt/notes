using System.Text;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;

namespace Notes.Features.Components.Upload;

/// <summary>
/// Puts an uploaded file in place once all of it is there: makes its folders, finds its name, and renames it there, under the lock of the
/// directories' settings (<see cref="ZippedFolders.NewEntryLocks"/>). A file is never overwritten.
/// </summary>
/// <param name="archives">The archived folders (the app always has them; the tests of uploads alone go without).</param>
internal sealed class UploadPlacer(EntryLocations locations, IPathService path, EntryLocks entryLocks,
    ZippedFolders.NewEntryLocks newEntryLocks, FolderConfigStore configs,
    LimitsConfig limits, UploadTexts texts, NameTexts nameTexts, ILogger logger, ZippedFolders.ArchivedFolders? archives,
    ZippedFolders.ArchivingReconciler? reconciler, ZippedFolders.FolderUses? folderUses)
{
    /// <summary>
    /// Puts it in place and returns the physical path it got, or null if it is gone (aborted, or deleted on the server). If it is refused
    /// (<see cref="UploadRefusedException.IsRefusal"/>), what was uploaded is deleted.
    /// </summary>
    public async Task<string?> PlaceAsync(UploadInProgress upload, UploadTarget target)
    {
        try
        {
            string directory = TargetDirectory(target.PhysicalDirectory, target.Folders);
            // The unzipped folders it is in aren't zipped meanwhile, which the request sees to only as long as it runs
            using IDisposable? uses = folderUses is null ? null : await folderUses.UseAllAroundAsync([Path.Combine(directory, target.Name)]);
            MoveToDiskOf(upload, directory);
            using (await entryLocks.EnterAsync(LockedPaths(target)))
                return await PlaceLockedAsync(upload, target);
        }
        catch (Exception e) when (UploadRefusedException.IsRefusal(e))
        {
            File.Delete(upload.PartPath);
            throw;
        }
    }

    /// <summary>
    /// The settings of the directory and of its folders on the way, where they are or will be: folders are made in each, and those of the last
    /// get the file's entry. All of the directory where the last one may become archived with the file.
    /// </summary>
    private string[] LockedPaths(UploadTarget target)
    {
        string[] directories = [.. Enumerable.Range(0, target.Folders.Count + 1)
            .Select(depth => TargetDirectory(target.PhysicalDirectory, [.. target.Folders.Take(depth)]))];
        return directories.Any(directory => newEntryLocks.PathFor(directory) == directory) ? [target.PhysicalDirectory]
            : [.. directories.Select(newEntryLocks.PathFor)];
    }

    private async Task<string?> PlaceLockedAsync(UploadInProgress upload, UploadTarget target)
    {
        if (upload.IsAborted)
            File.Delete(upload.PartPath);
        if (!File.Exists(upload.PartPath))
            return null;

        // The directory may have been made an archived folder meanwhile: then it is in its unzipped copy now
        string physicalDirectory = archives?.WhereItIsNow(target.PhysicalDirectory) ?? target.PhysicalDirectory;
        // Checked again now that nothing can change it: the directory may have gone while the parts arrived
        if (!Directory.Exists(physicalDirectory))
            throw new UploadRefusedException(StatusCodes.Status404NotFound, texts.DirectoryGone);
        physicalDirectory = EnterOrMakeFolders(physicalDirectory, target.Folders, target.MayCreate, target.MayEnter);

        // Never overwrite: pick the next free "name (n).ext"
        string baseName = Path.GetFileNameWithoutExtension(target.Name);
        string extension = Path.GetExtension(target.Name);
        string finalName = target.Name;
        for (int n = 1; ; n++)
        {
            string finalPath = Path.Combine(physicalDirectory, finalName);
            // The number that makes it free may make it too long (the name the user gave was checked before)
            if (Encoding.UTF8.GetByteCount(finalName) > NewNames.MaxNameBytes)
                throw new UploadRefusedException(StatusCodes.Status400BadRequest, texts.NumberedNameTooLong(target.Name, NewNames.MaxNameBytes));
            if (limits.IsTooLong(locations.ToVirtualPath(finalPath)))
                throw new UploadRefusedException(StatusCodes.Status400BadRequest,
                    nameTexts.PathTooLong(path.ToVirtualPath(finalPath), limits.MaxPathBytes));

            if (newEntryLocks.IsFree(finalPath))
            {
                if (!target.MayCreate(finalPath))
                    throw new AccessDeniedException(texts.CantCreate(finalName));

                try
                {
                    File.Move(upload.PartPath, finalPath);
                }
                catch (FileNotFoundException) when (!File.Exists(upload.PartPath))
                {
                    // Deleted on the server just now
                    return null;
                }
                catch (IOException) when (Path.Exists(finalPath))
                {
                    // Made outside of the app in the meantime: on to the next name
                    finalName = $"{baseName} ({n}){extension}";
                    continue;
                }

                configs.FileAdded(physicalDirectory, finalName);
                // (A crash right before this leaves a file that is only a file: nothing is lost)
                if (target.UnzipAfterwards && UploadedArchives.FormatOf(finalName) is not null)
                {
                    target.BeforeUnzipping?.Invoke(finalPath);
                    if (!configs.UnzipPending(physicalDirectory, finalName))
                        logger.LogWarning("{path} was uploaded to be unzipped, but its entry can't say so: it stays a file", finalPath);
                }
                string virtualPath = path.ToVirtualPath(finalPath);
                // Below an onLowestLevel folder, a directory that holds a file now is archived right away (which moves it into its copy)
                if (reconciler is not null)
                    await reconciler.ArchiveLowestLevelAfterChangeAsync(physicalDirectory);
                return path.ToPhysicalPath(virtualPath) ?? finalPath;
            }

            finalName = $"{baseName} ({n}){extension}";
        }
    }

    /// <summary>
    /// Its file moved to the disk of the directory, if it isn't there already (the bridges were changed since it was started): there it can be
    /// renamed into place, so that it appears at once and complete, not while it is copied. Copying takes long, so it is done without a lock.
    /// </summary>
    private void MoveToDiskOf(UploadInProgress upload, string physicalDirectory)
    {
        string userDirectory = Path.GetDirectoryName(upload.PartPath)!;
        EntryLocation target = locations.ConfiguredLocationOf(physicalDirectory);
        if (locations.ConfiguredLocationOf(userDirectory) == target || !File.Exists(upload.PartPath))
            return;

        string moved = Path.Combine(DirectoryOfUploads(target), Path.GetFileName(userDirectory), Path.GetFileName(upload.PartPath));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        // (By another name until it is whole: a copy that a crash cut off isn't taken for what was received)
        string unfinished = moved + ".copying";
        File.Move(upload.PartPath, unfinished, overwrite: true);
        File.Move(unfinished, moved);
        upload.PartPath = moved;
    }

    /// <summary>Where the parts of uploads are collected in the location, in a directory for each user.</summary>
    public static string DirectoryOfUploads(EntryLocation location) => Path.Combine(location.DataDirectory, "temp", "user");

    /// <summary>
    /// Where a file put into <paramref name="folders"/> inside <paramref name="physicalDirectory"/> ends up: the folders that are there as
    /// they are found (also through a bridge), the others where they would be made.
    /// </summary>
    public string TargetDirectory(string physicalDirectory, IReadOnlyList<string> folders)
    {
        foreach (string folder in folders)
            physicalDirectory = Existing(physicalDirectory, folder) ?? Path.Combine(physicalDirectory, folder);
        return physicalDirectory;
    }

    /// <summary>
    /// Goes down the folders from the directory, making those that aren't there (under the lock, which the caller holds), and returns the last.
    /// </summary>
    private string EnterOrMakeFolders(string physicalDirectory, IReadOnlyList<string> folders, Func<string, bool> mayCreate,
        Func<string, bool> mayEnter)
    {
        foreach (string folder in folders)
        {
            // One that is there, as the address would find it (in any case, or a bridge)
            if (Existing(physicalDirectory, folder) is { } existing)
            {
                if (!Directory.Exists(existing))
                    throw new UploadRefusedException(StatusCodes.Status409Conflict, texts.NotAFolder(folder));
                if (!mayEnter(existing))
                    throw new AccessDeniedException(texts.CantCreate(folder));
                physicalDirectory = existing;
                continue;
            }

            // Not there, but not free either: hidden by a bridge, or a link
            string made = Path.Combine(physicalDirectory, folder);
            if (!newEntryLocks.IsFree(made))
                throw new UploadRefusedException(StatusCodes.Status409Conflict, texts.NotAFolder(folder));
            if (!mayCreate(made))
                throw new AccessDeniedException(texts.CantCreate(folder));
            _ = Directory.CreateDirectory(made);
            physicalDirectory = made;
        }

        return physicalDirectory;
    }

    /// <summary>The entry of the name in the directory, as an address finds it, or null if there is none.</summary>
    private string? Existing(string physicalDirectory, string name)
    {
        string directory = locations.ToVirtualPath(physicalDirectory);
        return path.ToPhysicalPath(directory == "" ? name : directory + "/" + name);
    }
}
