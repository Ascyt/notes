using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;

namespace Notes.Features.Components.Upload;

/// <summary>
/// Takes the parts of uploads (docs/development/storage-operations.md, Uploads). They pile up in a file in the app's data that only gets its
/// real name once all of it has arrived (<see cref="UploadPlacer"/>).
/// </summary>
/// <param name="archives">The archived folders (the app always has them; the tests of uploads alone go without).</param>
public sealed class UploadService(EntryLocations locations, IPathService path, EntryLocks entryLocks, FolderConfigStore configs,
    LimitsConfig limits, TimeProvider time, UploadTexts texts, NameTexts nameTexts, ILogger<UploadService> logger,
    ZippedFolders.ArchivedFolders? archives = null, ZippedFolders.ArchivingReconciler? reconciler = null,
    ZippedFolders.FolderUses? folderUses = null, ZippedFolders.NewEntryLocks? newEntryLocks = null)
    : IUploadService
{
    private readonly UploadPlacer _placer = new(locations, path, entryLocks,
        newEntryLocks ?? new ZippedFolders.NewEntryLocks(entryLocks, locations, configs), configs, limits, texts, nameTexts, logger, archives,
        reconciler, folderUses);

    /// <summary>
    /// Those something was done with since the app started, by the names of their user's folder and their file. How one ended is remembered until
    /// it is cleared like a stale one.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string User, Guid Id), UploadInProgress> _known = new();

    /// <summary>
    /// How long an answer waits for the file to be put in place, before it says that this isn't done yet. (Real time. Well below the time after
    /// which proxies give up on a request.)
    /// </summary>
    public TimeSpan AnswersAfter { get; set; } = TimeSpan.FromSeconds(15);

    public string StartUpload(string userId, string physicalDirectory)
    {
        // Each one is a file on disk until it is finished or cleared as stale. (Two requests at once may get one more in: a bound, not a quota.)
        if (UserDirectories(userId).Where(Directory.Exists).Sum(directory => Directory.EnumerateFiles(directory).Count())
            >= limits.MaxUploadsInProgressPerUser)
            throw new UploadRefusedException(StatusCodes.Status429TooManyRequests,
                texts.TooManyUnfinished(limits.MaxUploadsInProgressPerUser));

        // The id is made here and only exists as a file in the user's own folder, so a part can only ever be
        // written to an upload that this user started (a made-up or someone else's id finds nothing)
        string userDirectory = UserDirectory(locations.ConfiguredLocationOf(physicalDirectory), userId);
        _ = Directory.CreateDirectory(userDirectory);
        Guid uploadId = Guid.NewGuid();
        using (FileStream file = new(Path.Combine(userDirectory, PartName(uploadId)), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            SetLastWriteTimeToNow(file);
        return uploadId.ToString("N");
    }

    public async Task<UploadStanding> ReceivePartAsync(string userId, Guid uploadId, UploadTarget target, UploadPart part)
    {
        if (Find(userId, uploadId) is not { } upload)
            return new UploadStanding(UploadStage.Gone);

        using (UploadInProgress.PartTurn? turn = await upload.TakeTurnAsync())
        {
            if (turn is null)
                throw SentAgain();
            try
            {
                if (upload.IsAborted)
                    return new UploadStanding(UploadStage.Gone);
                if (upload.Placing is { } placing)
                {
                    // All of it is there: only read, so that the browser gets to the answer
                    await part.Body.CopyToAsync(Stream.Null, turn.Superseded);
                    if (placing.IsFaulted)
                        return new UploadStanding(UploadStage.Gone);
                }
                else
                {
                    if (await WriteAsync(upload, part, turn.Superseded) is not { } received)
                        return new UploadStanding(UploadStage.Gone);
                    if (!part.IsLast || received < part.FileSize)
                        return new UploadStanding(UploadStage.Receiving, received);
                    upload.Place(() => PlaceAsync(upload, target));
                }
            }
            catch (OperationCanceledException) when (turn.Superseded.IsCancellationRequested)
            {
                throw SentAgain();
            }
        }
        return await StandingOf(upload);
    }

    public async Task<UploadStanding> GetStandingAsync(string userId, Guid uploadId)
        => Find(userId, uploadId) is { } upload ? await StandingOf(upload) : new UploadStanding(UploadStage.Gone);

    private async Task<UploadStanding> StandingOf(UploadInProgress upload)
    {
        if (upload.Placing is not { } placing)
            return new FileInfo(upload.PartPath) is { Exists: true } file
                ? new UploadStanding(UploadStage.Receiving, file.Length)
                : new UploadStanding(UploadStage.Gone);
        try
        {
            return await placing.WaitAsync(AnswersAfter) is { } virtualPath
                ? new UploadStanding(UploadStage.Finished, VirtualPath: virtualPath)
                : new UploadStanding(UploadStage.Gone);
        }
        catch (TimeoutException) when (!placing.IsCompleted)
        {
            return new UploadStanding(UploadStage.Placing);
        }
    }

    /// <summary>Writes the part, and returns how much of the file is there then; null if it is gone, or the part would leave a gap.</summary>
    private async Task<long?> WriteAsync(UploadInProgress upload, UploadPart part, CancellationToken superseded)
    {
        FileStream file;
        try
        {
            file = new FileStream(upload.PartPath, FileMode.Open, FileAccess.Write, FileShare.Read, 81920, useAsync: true);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        await using (file)
        {
            if (file.Length < part.Offset)
                return null;

            // What is there after it stays: a part that was sent again is the same as before
            file.Position = part.Offset;
            bool fits;
            try
            {
                fits = await CopyAtMostAsync(part.Body, file, limits.MaxUploadBytes - part.Offset, superseded);
                await file.FlushAsync(CancellationToken.None);
                if (part.IsLast && fits && !(file.Position < part.FileSize))
                    file.SetLength(file.Position);
            }
            finally
            {
                SetLastWriteTimeToNow(file);
                upload.LastUsed = Now;
            }
            if (fits)
                return file.Length;
        }

        File.Delete(upload.PartPath);
        UploadRefusedException tooLarge = new(StatusCodes.Status413PayloadTooLarge, texts.TooLarge(ByteSizes.Format(limits.MaxUploadBytes)));
        upload.Refuse(tooLarge);
        throw tooLarge;
    }

    /// <summary>Puts it in place, and returns the virtual path it got. After the request, possibly.</summary>
    private async Task<string?> PlaceAsync(UploadInProgress upload, UploadTarget target)
    {
        using IDisposable? carried = target.CarryRequest?.Invoke();
        try
        {
            if (await _placer.PlaceAsync(upload, target) is not { } physicalPath)
                return null;
            target.WhenPlaced?.Invoke(physicalPath);
            return path.ToVirtualPath(physicalPath);
        }
        catch (Exception e) when (!UploadRefusedException.IsRefusal(e))
        {
            // (Whoever waits for it is told that it failed. What was sent is still there, so the last part can be sent again.)
            logger.LogError(e, "Putting an upload in place in {directory} failed", target.PhysicalDirectory);
            upload.PlaceAgainLater();
            throw;
        }
        finally
        {
            upload.LastUsed = Now;
        }
    }

    public string TargetDirectory(string physicalDirectory, IReadOnlyList<string> folders) => _placer.TargetDirectory(physicalDirectory, folders);

    public async Task AbortUploadAsync(string userId, Guid uploadId)
    {
        if (Find(userId, uploadId) is not { } upload)
            return;
        upload.Abort();
        // (One that is being put in place stops by itself, before its last step)
        UploadInProgress.PartTurn? turn;
        while ((turn = await upload.TakeTurnAsync()) is null)
        {
            // (Something newer came: that finds it aborted, and ends)
        }
        using (turn)
            if (upload.Placing is null && Directory.Exists(Path.GetDirectoryName(upload.PartPath)))
                File.Delete(upload.PartPath);
    }

    public int DeleteStaleUploads(TimeSpan maxAge)
    {
        DateTime cutoff = Now - maxAge;
        foreach (((string User, Guid Id) key, UploadInProgress upload) in _known)
            if (!upload.IsBusy && upload.LastUsed < cutoff)
                _ = _known.TryRemove(key, out _);

        int deleted = 0;
        foreach (string userDirectory in ConfiguredLocations.Select(UploadPlacer.DirectoryOfUploads).Where(Directory.Exists)
                     .SelectMany(Directory.EnumerateDirectories))
        {
            foreach (string file in Directory.EnumerateFiles(userDirectory))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) >= cutoff || IsBusy(file))
                        continue;

                    File.Delete(file);
                    deleted++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // In use or already gone; the next run tries again
                }
            }

            // Only succeeds when nothing is left in it
            try
            {
                Directory.Delete(userDirectory);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return deleted;
    }

    // (Also by the name it has while it is copied to another disk)
    private bool IsBusy(string file)
        => Guid.TryParse(Path.GetFileName(file).Split('.')[0], out Guid id)
           && _known.TryGetValue((Path.GetFileName(Path.GetDirectoryName(file)!), id), out UploadInProgress? upload) && upload.IsBusy;

    /// <summary>The user's upload, or null if they have none of that id.</summary>
    private UploadInProgress? Find(string userId, Guid uploadId)
    {
        (string, Guid) key = (UserFolders.NameOf(userId), uploadId);
        if (_known.TryGetValue(key, out UploadInProgress? known))
        {
            known.LastUsed = Now;
            return known;
        }
        // (In any of the locations: the directory it goes into may be reached through another one by now)
        string? partPath = UserDirectories(userId).Select(directory => Path.Combine(directory, PartName(uploadId))).FirstOrDefault(File.Exists);
        return partPath is null ? null : _known.GetOrAdd(key, _ => new UploadInProgress(partPath, Now));
    }

    private UploadRefusedException SentAgain() => new(StatusCodes.Status409Conflict, texts.PartSentAgain);

    /// <summary>
    /// Marks the upload as written to now, by the app's clock: <see cref="DeleteStaleUploads"/> compares this time with the clock, so both
    /// must come from the same one (the file system's own time would be another clock, as far as the tests are concerned).
    /// </summary>
    private void SetLastWriteTimeToNow(FileStream file) => File.SetLastWriteTimeUtc(file.SafeFileHandle, Now);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private IEnumerable<EntryLocation> ConfiguredLocations => locations.Bridges.Prepend(locations.Root);

    /// <summary>The folder of the user's uploads in each location, whether it is there or not.</summary>
    private IEnumerable<string> UserDirectories(string userId) => ConfiguredLocations.Select(location => UserDirectory(location, userId));

    private static string UserDirectory(EntryLocation location, string userId)
        => Path.Combine(UploadPlacer.DirectoryOfUploads(location), UserFolders.NameOf(userId));

    /// <summary>Copies at most <paramref name="maxBytes"/>; false if the source has more (what was copied is then of no use).</summary>
    private static async Task<bool> CopyAtMostAsync(Stream source, Stream destination, long maxBytes, CancellationToken superseded)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, superseded)) > 0)
        {
            copied += read;
            if (copied > maxBytes)
                return false;
            // (Not cancelled within a write: what counts as received is all there)
            await destination.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None);
        }

        return true;
    }

    private static string PartName(Guid uploadId) => uploadId.ToString("N") + ".part";
}
