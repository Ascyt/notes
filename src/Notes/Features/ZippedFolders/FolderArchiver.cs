using System.Diagnostics;
using Notes.Features.Components.Archive;
using Notes.Features.Components.Download;
using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders;

/// <summary>What <see cref="FolderArchiver.Recover"/> found a folder to be in.</summary>
public enum ArchivedFolderState
{
    /// <summary>Only the archive: nothing is unzipped.</summary>
    Zipped,

    /// <summary>
    /// The unzipped copy is there, and is what the folder holds now (it may have changes the archive hasn't): it is to be zipped again, not
    /// thrown away.
    /// </summary>
    Unzipped,

    /// <summary>Neither the archive nor an unzipped copy (only ever from outside the app: someone deleted it).</summary>
    Missing
}

/// <summary>
/// Zips a folder's unzipped copy into its archive and unzips it again, so that at no point (a crash, a power cut) is anything lost: there is
/// always either an unzipped copy that holds everything, or an archive that does, and <see cref="Recover"/> tells which from what is on disk.
/// <para>Zipping (<see cref="ZipAsync"/>):</para>
/// <list type="number">
/// <item>The new archive is written next to the old one (<see cref="ArchivedFolder.NewArchivePath"/>) and flushed to the disk, noting the hash
/// of every file as it goes in.</item>
/// <item>It is read back: it must hold exactly those files with those hashes, and the same directories.</item>
/// <item>It takes the old one's place with a rename, which either happens or doesn't.</item>
/// <item>Only then is the unzipped copy renamed into the work directory (it is gone at once) and deleted there.</item>
/// </list>
/// <para>Unzipping (<see cref="UnzipAsync"/>): into the work directory, flushed to the disk, then renamed into place. Until that rename, the
/// archive is what counts.</para>
/// Neither may run twice at once for the same folder, nor while its unzipped copy is changed: that is the caller's to make sure of.
/// </summary>
/// <param name="settings">For <see cref="ArchivesConfig.OverwritePasses"/> (its default without).</param>
public sealed class FolderArchiver(ILogger<FolderArchiver> logger, ArchivesConfig? settings = null)
{
    /// <summary>How often plaintext that goes (an encrypted folder's unzipped copy) is overwritten first.</summary>
    private int OverwritePasses => (settings ?? new ArchivesConfig()).OverwritePasses;

    /// <summary>
    /// As the listing has it: hidden and system entries go in like any other, and a directory that can't be read must fail the zipping
    /// rather than look empty.
    /// </summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>Called at each point between the steps (only the tests listen, to stop it there).</summary>
    public Action<ArchiveStep>? StepReached { get; set; }

    // ---- Zipping

    /// <summary>
    /// Zips the unzipped copy into the archive (replacing the old one, if there is one) and deletes the copy. Throws an
    /// <see cref="IOException"/> if it fails: the copy is then still there (and counts), and the archive is the old one, or, if only taking the
    /// copy away failed, the new one, which holds the same.
    /// </summary>
    /// <param name="work">
    /// Told how far it got, by its steps (<see cref="WorkSteps.Zipping"/>). Stops it, also in the middle of a file, until the new archive takes
    /// the old one's place (the copy is then as it was); from there on it is finished.
    /// </param>
    /// <returns>How many bytes the files of the copy had together.</returns>
    public async Task<long> ZipAsync(ArchivedFolder folder, ArchiveOptions options, WorkProgress work)
    {
        if (!Directory.Exists(folder.UnzippedDirectory))
            throw new DirectoryNotFoundException($"{folder.UnzippedDirectory} is not there to be zipped.");

        DeleteIfThere(folder.NewArchivePath);
        long bytes;
        try
        {
            FolderManifest zipped = new();
            int filesOpened = 0;
            void Opened()
            {
                if (++filesOpened == 2)
                    Reached(ArchiveStep.WritingArchive);
            }

            // (Off the caller's thread: it may be a request, which shouldn't wait for a big folder to be walked)
            work.Begin(WorkPhases.Measuring);
            (bytes, int files) = await Task.Run(() => MeasureCopy(folder.UnzippedDirectory, work.Token), work.Token);
            work.Begin(WorkPhases.Writing, files, bytes, options.Password is null ? null : WorkPhases.Encrypting);
            await ArchiveWriter.WriteAsync(ContentsOf(folder.UnzippedDirectory, "", zipped, Opened), options, folder.NewArchivePath, work);
            DurableFiles.FlushFile(folder.NewArchivePath);
            Reached(ArchiveStep.ArchiveWritten);

            work.Begin(WorkPhases.Checking, zipped.FileCount, bytes);
            FolderManifest inArchive = await Task.Run(() => ArchiveReading.ManifestOf(folder.NewArchivePath, options.Format, options.Password,
                work), work.Token);
            if (!inArchive.SameAs(zipped))
                throw new ArchiveUnreadableException($"The new archive of {folder.UnzippedDirectory} doesn't hold what was zipped.");
            Reached(ArchiveStep.ArchiveChecked);

            // (Once more: writing takes long for a big one)
            string folderPath = Path.GetDirectoryName(folder.ArchivePath)!;
            if (KnownArchives.UnknownIn(folderPath, folder.UnzippedDirectory).Count > 0)
                throw new ArchiveChangedException(folderPath);

            // The archive it replaces wasn't encrypted: overwritten first (the copy, which counts, is still there). There is no way back from
            // here, so it is finished.
            work.Finish();
            KnownArchives.Forget(folder.UnzippedDirectory);
            work.Begin(WorkPhases.Replacing, bytes: folder.ShredsReplacedArchives ? BytesToOverwrite(folder.ArchivePath, folder.FormerArchivePath) : 0);
            if (folder.ShredsReplacedArchives)
                Shredding.Overwrite(folder.ArchivePath, OverwritePasses, work);
            File.Move(folder.NewArchivePath, folder.ArchivePath, overwrite: true);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(folder.ArchivePath)!);
            Reached(ArchiveStep.ArchiveReplaced);
        }
        catch
        {
            // The old archive and the copy are as they were: only the new archive is to be taken away
            DeleteIfThere(folder.NewArchivePath);
            throw;
        }

        // The archive of the format it had: gone before the copy, so that two archives are only ever there while the copy counts. If it
        // can't be deleted, zipping fails here (the copy stays, and counts).
        if (folder.FormerArchivePath is { } former && !string.Equals(former, folder.ArchivePath, StringComparison.OrdinalIgnoreCase)
            && File.Exists(former))
        {
            if (folder.ShredsReplacedArchives)
                Shredding.Overwrite(former, OverwritePasses, work);
            File.Delete(former);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(folder.ArchivePath)!);
        }

        // From here on, the archive holds everything: the copy can go. Renamed first, so that it is gone at once and a half deleted copy
        // is never taken for the folder.
        string trash = Path.Combine(TrashDirectory(folder), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(trash)!);
        Directory.Move(folder.UnzippedDirectory, trash);
        DurableFiles.FlushDirectory(Path.GetDirectoryName(folder.UnzippedDirectory)!);
        Reached(ArchiveStep.UnzippedMovedAway);

        // (The copy of an encrypted one is what the encryption is for: overwritten before it is deleted)
        bool shred = options.Password is not null;
        (int toDelete, long toOverwrite) = SizeOfTrash(trash);
        work.Begin(WorkPhases.Deleting, toDelete, shred ? toOverwrite : 0, shred ? WorkPhases.Overwriting : null);
        DeleteTrash(trash, afterDeletingSome: () => Reached(ArchiveStep.DeletingUnzipped), shred, work);
        return bytes;
    }

    /// <summary>
    /// How many files are in the directory, and how much is written to overwrite them (for telling how far deleting it got); 0 if it can't
    /// be told.
    /// </summary>
    private (int Files, long ToOverwrite) SizeOfTrash(string directory)
    {
        try
        {
            int files = 0;
            long bytes = 0;
            foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles("*", DiskEntries.AllWithoutLinks))
            {
                files++;
                bytes += file.Length;
            }
            return (files, bytes * OverwritePasses);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (0, 0);
        }
    }

    /// <summary>How much is written to overwrite those of the files that are there.</summary>
    private long BytesToOverwrite(params string?[] files)
        => files.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Select(file => new FileInfo(file)).Where(file => file.Exists)
            .Sum(file => file.Length) * OverwritePasses;

    /// <summary>
    /// What the files of the unzipped copy have together, as <see cref="ContentsOf"/> takes them (no links, not <c>_/temp</c>): only for
    /// telling how far zipping got, so what can't be read is skipped (the writer fails on it).
    /// </summary>
    private static (long Bytes, int Files) MeasureCopy(string root, CancellationToken cancellationToken)
    {
        long bytes = 0;
        int files = 0;
        EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = true };
        string leftOut = Path.Combine(root, PathService.ReservedName, "temp");
        Stack<string> pending = new([root]);
        while (pending.TryPop(out string? directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options))
                {
                    if (PathService.IsLink(entry))
                        continue;
                    if (entry is FileInfo file)
                    {
                        bytes += file.Length;
                        files++;
                    }
                    else if (!string.Equals(entry.FullName, leftOut, StringComparison.OrdinalIgnoreCase))
                        pending.Push(entry.FullName);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Only for telling how far it got
            }
        }
        return (bytes, files);
    }

    /// <summary>
    /// The unzipped copy as the writer lists it, everything in it but links (which could point anywhere), with the hash of each file noted in
    /// <paramref name="manifest"/> as it is read.
    /// </summary>
    private ZipFolderEntry ContentsOf(string directory, string relativePath, FolderManifest manifest, Action opened)
        => new(Path.GetFileName(directory), () => new DirectoryInfo(directory).EnumerateFileSystemInfos("*", ListOptions)
            .Where(entry =>
            {
                // The temporary files of the folder's own data (_/temp: half done work, and the copies of archived folders unzipped inside
                // it, which are zipped into their own archives first) are never part of it
                if (entry is DirectoryInfo && relativePath == PathService.ReservedName && entry.Name == "temp")
                    return false;
                // (Nor is the folder's own data, where that is all there is in it)
                if (entry is DirectoryInfo && relativePath == "" && entry.Name == PathService.ReservedName && HoldsOnlyTemp(entry.FullName))
                    return false;
                if (!PathService.IsLink(entry))
                    return true;
                logger.LogWarning("{link} is a link, which is left out of the archive", entry.FullName);
                return false;
            })
            .Select(entry =>
            {
                string path = relativePath == "" ? entry.Name : relativePath + "/" + entry.Name;
                if (entry is DirectoryInfo inner)
                {
                    manifest.AddDirectory(path);
                    return (ZipEntry)ContentsOf(inner.FullName, path, manifest, opened);
                }
                return new ZipFileEntry(entry.Name, entry.LastWriteTime, () =>
                {
                    opened();
                    FileStream file = new(entry.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                    return new HashingReadStream(file, hash => manifest.AddFile(path, hash));
                });
            }));

    private static bool HoldsOnlyTemp(string data)
        => Directory.EnumerateFileSystemEntries(data, "*", ListOptions).All(entry => Path.GetFileName(entry) == "temp");

    // ---- Unzipping

    /// <summary>
    /// Unzips the archive into the unzipped copy, which must not be there yet. Throws an <see cref="IOException"/> if it fails
    /// (<see cref="ArchiveUnreadableException"/> if the archive can't be read, also for a wrong password), nothing being unzipped then.
    /// </summary>
    /// <param name="work">
    /// Told how far it got, by its steps (<see cref="WorkSteps.Unzipping"/>). Stops it, also in the middle of a file, until what was unzipped
    /// is put in place.
    /// </param>
    /// <returns>How many bytes the files have together, unzipped.</returns>
    public async Task<long> UnzipAsync(ArchivedFolder folder, string? password, WorkProgress work)
    {
        if (Directory.Exists(folder.UnzippedDirectory))
            throw new IOException($"{folder.UnzippedDirectory} is unzipped already.");

        string staging = Path.Combine(StagingDirectory(folder), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(staging);
        try
        {
            // (As it is before it is read: one that is replaced meanwhile is another one)
            ArchiveStamp archive = ArchiveStamp.Of(folder.ArchivePath);
            (long bytes, int files) = await Task.Run(() => Extract(folder, password, staging, work), work.Token);
            KnownArchives.Record(staging, [archive]);
            work.Begin(WorkPhases.Placing, files);
            DurableFiles.FlushTree(staging, work);
            Reached(ArchiveStep.Unzipped);

            work.Finish();
            _ = Directory.CreateDirectory(Path.GetDirectoryName(folder.UnzippedDirectory)!);
            Directory.Move(staging, folder.UnzippedDirectory);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(folder.UnzippedDirectory)!);
            Reached(ArchiveStep.UnzippedInPlace);
            return bytes;
        }
        catch
        {
            DeleteTrash(staging, afterDeletingSome: null, shred: password is not null, WorkProgress.Unseen());
            throw;
        }
    }

    /// <returns>How many bytes the files have together, and how many there are.</returns>
    private (long Bytes, int Files) Extract(ArchivedFolder folder, string? password, string staging, WorkProgress work)
    {
        long bytes = 0;
        int files = 0;
        work.Begin(WorkPhases.Unzipping);
        (int entries, long declared) = ArchiveReading.DeclaredSize(folder.ArchivePath, folder.Format, password);
        work.SetTotal(entries, declared);
        ArchiveReading.ForEachEntry(folder.ArchivePath, folder.Format, password, (entry, contents) =>
        {
            string target = TargetOf(staging, entry.Path, folder.ArchivePath);
            // (Where the folder's own data goes)
            if (contents is not null && entry.Path == PathService.ReservedName)
                throw new ArchiveUnreadableException($"{folder.ArchivePath} has an entry that can't be unzipped: {entry.Path}");
            if (contents is null)
                _ = Directory.CreateDirectory(target);
            else
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                // CreateNew: an entry that is there twice (or twice but for case, where the file system doesn't tell them apart) fails rather
                // than one replacing the other
                using (FileStream file = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920))
                {
                    work.Copy(contents, file);
                    bytes += file.Length;
                }
                if (entry.LastWriteTimeUtc is { } time)
                    File.SetLastWriteTimeUtc(target, time);
                if (++files == 1)
                    Reached(ArchiveStep.Unzipping);
            }
            work.Add(files: 1);
        }, work.Token);
        return (bytes, files);
    }

    /// <summary>
    /// Where the entry goes in <paramref name="staging"/>. An entry whose path would lead out of it (<c>..</c>, a drive, a path from the root),
    /// or that no file could be named, makes the archive one that can't be unzipped.
    /// </summary>
    internal static string TargetOf(string staging, string entryPath, string archivePath)
    {
        string[] parts = entryPath.Split('/');
        // (What a name can't have is up to the system: on Windows also "\" and ":", which are fine in a name on Linux)
        if (entryPath.Length == 0 || parts.Any(part => part is "" or "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new ArchiveUnreadableException($"{archivePath} has an entry that can't be unzipped: {entryPath}");

        string target = Path.GetFullPath(Path.Combine([staging, .. parts]));
        if (!target.StartsWith(Path.GetFullPath(staging) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArchiveUnreadableException($"{archivePath} has an entry that can't be unzipped: {entryPath}");
        return target;
    }

    // ---- After a crash

    /// <summary>
    /// What the folder is in, after taking away what a zipping that didn't finish left (the new archive, which isn't the one that counts until
    /// it is renamed). What an unzipped copy of <see cref="ArchivedFolderState.Unzipped"/> holds is the folder's.
    /// </summary>
    public ArchivedFolderState Recover(ArchivedFolder folder)
    {
        string folderPath = Path.GetDirectoryName(folder.ArchivePath)!;
        foreach (string written in ArchivedFolder.ArchivePathsIn(folderPath).Select(path => path + ".new").Where(File.Exists))
        {
            logger.LogWarning("Deleting {archive}, which was being written when the app stopped", written);
            DeleteIfThere(written);
        }

        if (Directory.Exists(folder.UnzippedDirectory))
        {
            // Both formats: the app stopped while the filetype was changed, between the new archive taking its place and the old one being
            // deleted. The copy counts; the older archive is the one that was being replaced.
            // (One put there on the server is neither: it stays, and is told)
            string[] archives = [.. ArchivedFolder.ArchivePathsIn(folderPath).Where(File.Exists)];
            if (archives.Length == 2 && KnownArchives.UnknownIn(folderPath, folder.UnzippedDirectory).Count == 0)
            {
                string older = archives.MinBy(File.GetLastWriteTimeUtc)!;
                logger.LogWarning("Deleting {archive}, which was being replaced by the other format when the app stopped", older);
                DeleteIfThere(older);
            }
            return ArchivedFolderState.Unzipped;
        }
        return File.Exists(folder.ArchivePath) ? ArchivedFolderState.Zipped : ArchivedFolderState.Missing;
    }

    /// <summary>
    /// What is left in the work directory: copies that were being unzipped (the archive still counts for them), unzipped copies that were
    /// being deleted (their archive holds everything), and archives that were unpacked from another one to be read. Whatever is there is never needed, and is deleted by <see cref="DeleteLeftovers"/>.
    /// Only what is there now is found: what zipping and unzipping make later is theirs, and mustn't be deleted by the one that runs behind
    /// the start.
    /// </summary>
    public List<string> FindLeftovers(string workDirectory)
    {
        List<string> found = [];
        foreach (string kind in new[] { StagingName, TrashName, CheckingName })
        {
            string directory = Path.Combine(workDirectory, kind);
            if (Directory.Exists(directory))
                found.AddRange(Directory.EnumerateDirectories(directory));
        }
        return found;
    }

    /// <summary>
    /// Deletes what <see cref="FindLeftovers"/> found, logging how far it got: with many files, and each overwritten first, it takes long.
    /// What isn't deleted when it is cancelled (or fails) is found again at the next start.
    /// </summary>
    /// <param name="work">Told how far it got, by its steps (<see cref="WorkSteps.DeletingLeftovers"/>), and what stops it.</param>
    /// <exception cref="OperationCanceledException">If it was cancelled.</exception>
    public void DeleteLeftovers(IReadOnlyList<string> leftovers, WorkProgress work)
    {
        work.Begin(WorkPhases.Measuring);
        List<(int Files, long ToOverwrite)> sizes = [];
        foreach (string left in leftovers)
        {
            work.ThrowIfCancelled();
            sizes.Add(SizeOfTrash(left));
        }
        int total = sizes.Sum(size => size.Files);
        logger.LogInformation("Deleting {count} folder(s) with {files} file(s) which nobody needs any more; each file is "
            + "overwritten {passes} time(s) first", leftovers.Count, total, OverwritePasses);

        Stopwatch stopwatch = Stopwatch.StartNew();
        TimeSpan lastReport = TimeSpan.Zero;
        int done = 0;
        work.Begin(WorkPhases.DeletingLeftovers, total, sizes.Sum(size => size.ToOverwrite));
        foreach (string left in leftovers)
        {
            work.ThrowIfCancelled();
            logger.LogInformation("Deleting {directory}", left);
            // (Whether it was of an encrypted folder isn't known any more: overwritten in any case. Called after each file.)
            DeleteTrash(left, afterDeletingSome: null, shred: true, work, deletedOne: () =>
            {
                done++;
                if (stopwatch.Elapsed - lastReport < LeftoverReportInterval)
                    return;
                lastReport = stopwatch.Elapsed;
                logger.LogInformation("Deleted {deleted} of {count} file(s) so far ({seconds:0} s)", done, total, stopwatch.Elapsed.TotalSeconds);
            });
        }
        logger.LogInformation("Deleted what zipping or unzipping left, after {seconds:0.0} s", stopwatch.Elapsed.TotalSeconds);
    }

    /// <summary>How often <see cref="DeleteLeftovers"/> says how far it got.</summary>
    private static readonly TimeSpan LeftoverReportInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Deletes the files and directories, which nobody needs any more: they are renamed into the work directory first, so that they are gone at
    /// once, and what a crash leaves of them is deleted at the next start (<see cref="DeleteLeftovers"/>). From the rename on it is finished.
    /// </summary>
    /// <param name="shred">Whether each file is overwritten first (<see cref="Shredding"/>).</param>
    /// <param name="work">Told how far deleting got, in the step <see cref="WorkPhases.DeletingEntries"/>.</param>
    /// <exception cref="IOException">If one can't be renamed (in use): those renamed before it are deleted, the others stay.</exception>
    public void DeleteForGood(string workDirectory, IReadOnlyList<string> entries, bool shred, WorkProgress work)
    {
        string trash = Path.Combine(workDirectory, TrashName, Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(trash);
        work.Finish();
        try
        {
            foreach (string entry in entries)
            {
                string target = Path.Combine(trash, Path.GetFileName(entry));
                if (Directory.Exists(entry))
                    Directory.Move(entry, target);
                else
                    File.Move(entry, target);
            }
            foreach (string directory in entries.Select(entry => Path.GetDirectoryName(entry)!).Distinct())
                DurableFiles.FlushDirectory(directory);
        }
        finally
        {
            (int files, long toOverwrite) = SizeOfTrash(trash);
            work.Begin(WorkPhases.DeletingEntries, files, shred ? toOverwrite : 0, shred ? WorkPhases.OverwritingEntries : null);
            DeleteTrash(trash, afterDeletingSome: null, shred, work);
        }
    }

    /// <summary>Renames the directory to where what is deleted goes, so that it is gone at once: a crash leaves it to the next start.</summary>
    /// <returns>Where it is now.</returns>
    internal string TakeAway(string workDirectory, string directory)
    {
        string trash = Path.Combine(workDirectory, TrashName, Guid.NewGuid().ToString("N"));
        CopyMoveMarker.Rename(directory, trash);
        return trash;
    }

    /// <summary>Deletes what <see cref="TakeAway"/> renamed, without overwriting it. What can't be is left to the next start.</summary>
    internal void DeleteTakenAway(string directory, WorkProgress work)
    {
        work.Begin(WorkPhases.DeletingEntries, SizeOfTrash(directory).Files);
        DeleteTrash(directory, afterDeletingSome: null, shred: false, work);
    }

    // ---- The work directory

    private const string StagingName = "unzipping";
    private const string TrashName = "deleting";
    private const string CheckingName = "checking";

    private static string StagingDirectory(ArchivedFolder folder) => Path.Combine(folder.WorkDirectory, StagingName);
    private static string TrashDirectory(ArchivedFolder folder) => Path.Combine(folder.WorkDirectory, TrashName);

    /// <summary>A new directory for an archive that is in another one, while it is read (<see cref="ZippedContentsReader"/>).</summary>
    internal string NewCheckingDirectory(string workDirectory)
        => Directory.CreateDirectory(Path.Combine(workDirectory, CheckingName, Guid.NewGuid().ToString("N"))).FullName;

    /// <param name="shred">Whether it is overwritten first: it is readable here, and wasn't where it came from.</param>
    internal void DeleteCheckingDirectory(string directory, bool shred)
        => DeleteTrash(directory, afterDeletingSome: null, shred, WorkProgress.Unseen());

    private void Reached(ArchiveStep step) => StepReached?.Invoke(step);

    private void DeleteIfThere(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not delete {file}", file);
        }
    }

    /// <summary>
    /// Deletes a directory of the work directory, files first. Failing doesn't fail what deletes it: the next start deletes what is left.
    /// </summary>
    /// <param name="afterDeletingSome">Called once the first file is deleted (for the tests: a copy that is partly deleted).</param>
    /// <param name="shred">Whether each file is overwritten first (<see cref="Shredding"/>).</param>
    /// <param name="work">Told each file, and the bytes overwritten; stops it if it is cancelled (what is left stays).</param>
    /// <param name="deletedOne">Called after each file.</param>
    private void DeleteTrash(string directory, Action? afterDeletingSome, bool shred, WorkProgress work, Action? deletedOne = null)
    {
        try
        {
            if (!Directory.Exists(directory))
                return;
            bool first = true;
            // (A link in it is deleted at the end, with the directory: what it leads to is none of the folder's, and stays)
            foreach (string file in Directory.EnumerateFiles(directory, "*", DiskEntries.AllWithoutLinks))
            {
                work.ThrowIfCancelled();
                File.SetAttributes(file, FileAttributes.Normal);
                if (shred)
                    Shredding.Overwrite(file, OverwritePasses, work);
                File.Delete(file);
                work.Add(files: 1);
                deletedOne?.Invoke();
                if (first)
                    afterDeletingSome?.Invoke();
                first = false;
            }
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not delete {directory}; it is deleted at the next start", directory);
        }
    }
}
