using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.OwnFiles;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Components.Upload;

/// <summary>How unzipping an uploaded archive ended (<see cref="UploadedArchiveUnzipper"/>).</summary>
/// <param name="FolderVirtualPath">The folder it went into; null if it failed (or was given up: the archive was gone).</param>
/// <param name="LeftOut">The entries that were left out, as they can't be entries here (see <see cref="UploadedArchives.IsLeftOut"/>).</param>
/// <param name="Error">Why it failed, or null.</param>
public sealed record UnzipOutcome(string? FolderVirtualPath, int LeftOut, string? Error)
{
    /// <summary>Why any of the app's own files in it that were to come in didn't (<see cref="IncomingOwnFiles.Prepare"/>).</summary>
    public IReadOnlyList<string> OwnFilesLeftOut { get; init; } = [];
}

/// <summary>An uploaded archive that is being unzipped (<see cref="Outcome"/> null), or was lately.</summary>
/// <param name="PhysicalPath">Where the archive is (or was).</param>
/// <param name="Status">How far it got, while it is being unzipped.</param>
public sealed record UploadUnzipping(string PhysicalPath, WorkStatus? Status, UnzipOutcome? Outcome);

/// <summary>
/// Unzips uploaded archives in the background, one after the other, each into a new folder next to it named after it ("name (n)" if taken),
/// which then takes its place. The upload itself is finished by then: the archive is a file like any other, whose entry in the configuration
/// says that it is to be unzipped (<see cref="FileEntry.UnzipPending"/>), so the listing shows a bar for it, and a restart loses nothing: the
/// listing of its folder starts it again (<see cref="EnsureRunning"/>). What fails leaves the archive as it is, with the reason in its entry
/// (<see cref="FileEntry.UnzipError"/>), and is not tried again.
/// </summary>
/// <remarks>
/// It is unzipped into the app's data of the location (the same volume), without a lock, and only put in place under the lock of the archive
/// and its directory's settings (<see cref="NewEntryLocks"/>), in one move: nothing half unzipped is ever an entry. If the archive is gone by then (renamed, moved, deleted), or its entry no longer
/// says it is to be unzipped (an admin removed that), what was unzipped is thrown away. Who uploaded it was checked when it was uploaded (that
/// they may create the folder); the folder is not checked again, nor the number its name may get. Whether they may bring in the settings in it is
/// (<see cref="IncomingOwnFiles"/>), as long as it is known who it was.
/// </remarks>
public sealed class UploadedArchiveUnzipper(EntryLocations locations, IPathService path, EntryLocks entryLocks, FolderConfigStore configs,
    LimitsConfig limits, UploadTexts texts, NameTexts nameTexts, HistoryService history, ILogger<UploadedArchiveUnzipper> logger,
    UnzipChoices choices, IncomingOwnFiles incomingOwnFiles, Passwords.PasswordLocks passwordLocks,
    IHostApplicationLifetime lifetime, NewEntryLocks newEntryLocks, FolderUses? folderUses = null, ArchivedFolders? archives = null,
    ArchivingReconciler? reconciler = null, Operations.StorageOperations? operations = null)
{
    public const string StagingKind = "unzip";

    /// <summary>How long it is remembered how one ended, for the bar that asks about it.</summary>
    private static readonly TimeSpan KeepOutcomes = TimeSpan.FromMinutes(10);

    private sealed class Job(string physicalPath, ClaimsPrincipal user, CancellationToken stopping)
    {
        public string PhysicalPath { get; } = physicalPath;
        public ClaimsPrincipal User { get; } = user;

        /// <summary>How far it got, and what stops it: the app stopping, or who cancels it.</summary>
        public WorkProgress Work { get; } = new(WorkSteps.UnzippingUpload, stopping);

        public Operations.RunningOperation? Operation { get; set; }

        /// <summary>Why it failed, for the toast of the operation, if it did (the mark of the upload says it in more words).</summary>
        public Operations.OperationReason FailedAs { get; set; } = Operations.OperationReason.ToldElsewhere;

        /// <summary>How many entries the archive says it has, once that is known.</summary>
        public int? Entries { get; set; }
    }

    private readonly ConcurrentDictionary<string, Job> _jobs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (UnzipOutcome Outcome, DateTime At)> _outcomes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Those to be unzipped once storage operations are switched on again, with who uploaded them.</summary>
    private readonly ConcurrentDictionary<string, ClaimsPrincipal?> _waitingForSwitch = new(StringComparer.OrdinalIgnoreCase);

    // One at a time: unzipping is mostly the disk's work, two at once only take longer each
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    /// <summary>
    /// Unzips the archive (its physical path, whose entry says it is to be unzipped) soon, unless that is under way already. The history
    /// records the change as <paramref name="user"/>'s (the app's if null: after a restart).
    /// </summary>
    public void Start(string physicalPath, ClaimsPrincipal? user)
    {
        if (operations is { AreSwitchedOn: false })
        {
            _waitingForSwitch[physicalPath] = user;
            // (Switched on just now: started here, or by StartWaiting, whichever takes it)
            if (!operations.AreSwitchedOn || !_waitingForSwitch.TryRemove(physicalPath, out _))
                return;
        }
        Job job = new(physicalPath, user ?? new ClaimsPrincipal(), lifetime.ApplicationStopping);
        if (!_jobs.TryAdd(physicalPath, job))
            return;
        // (In the list of operations from now on, also while it waits for its turn; one started after a restart is the app's)
        job.Operation = operations?.Begin(Operations.OperationKind.UnzippingUpload, physicalPath, job.Work, job.User);
        _ = Task.Run(() => RunAsync(job));
    }

    /// <summary>Storage operations are switched on again: starts those that waited for it.</summary>
    public void StartWaiting()
    {
        foreach (string physicalPath in _waitingForSwitch.Keys)
            if (_waitingForSwitch.TryRemove(physicalPath, out ClaimsPrincipal? user))
                Start(physicalPath, user);
    }

    /// <summary>
    /// For the listing, which shows a bar for an archive whose entry says it is to be unzipped: starts it if it doesn't run (after a restart).
    /// False if it waits for storage operations to be switched on.
    /// </summary>
    public bool EnsureRunning(string physicalPath)
    {
        if (!_jobs.ContainsKey(physicalPath) && !_waitingForSwitch.ContainsKey(physicalPath))
            Start(physicalPath, user: null);
        return !_waitingForSwitch.ContainsKey(physicalPath);
    }

    /// <summary>How far unzipping it got, or null if it isn't being unzipped.</summary>
    public WorkStatus? StatusOf(string physicalPath)
        => _jobs.TryGetValue(physicalPath, out Job? job) ? job.Work.Status : null;

    /// <summary>Whether any is being unzipped now (or waits for its turn).</summary>
    public bool AnyRunning => !_jobs.IsEmpty;

    /// <summary>Those being unzipped now, and those that ended lately (as long as it is remembered how).</summary>
    public IReadOnlyList<UploadUnzipping> Recent()
    {
        DateTime since = DateTime.UtcNow - KeepOutcomes;
        return
        [
            .. _jobs.Values.Select(job => new UploadUnzipping(job.PhysicalPath, job.Work.Status, null)),
            .. _outcomes.Where(ended => ended.Value.At >= since && !_jobs.ContainsKey(ended.Key))
                .Select(ended => new UploadUnzipping(ended.Key, null, ended.Value.Outcome))
        ];
    }

    /// <summary>How unzipping it ended lately, if it did.</summary>
    public UnzipOutcome? OutcomeOf(string physicalPath)
        => _outcomes.TryGetValue(physicalPath, out var outcome) ? outcome.Outcome : null;

    /// <summary>
    /// Deletes what unzipping left in the app's data of every location when the app stopped: unzipping starts over (the archive is still
    /// there, and its entry still says it is to be unzipped). When the app starts, before anything is unzipped.
    /// </summary>
    public void ClearLeftovers()
    {
        foreach (EntryLocation location in locations.All)
        {
            string staging = Path.Combine(location.DataDirectory, "temp", StagingKind);
            try
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Could not delete what unzipping left in {staging}", staging);
            }
        }
    }

    private async Task RunAsync(Job job)
    {
        CancellationToken stopping = job.Work.Token;
        UnzipOutcome? outcome = null;
        bool broken = false;
        bool startsAgain = false;
        bool isLeftForNextStart = false;
        try
        {
            // Pending while another one is unzipped: which one is said
            if (!_oneAtATime.Wait(0, CancellationToken.None))
            {
                job.Work.BeginWaiting(forId: operations?.EarliestOf(Operations.OperationKind.UnzippingUpload,
                    other => string.Equals(other.PhysicalPath, job.PhysicalPath, StringComparison.OrdinalIgnoreCase)));
                await _oneAtATime.WaitAsync(stopping);
                job.Work.EndWaiting();
            }
            try
            {
                // (The archived folder it is in, if any, isn't zipped meanwhile: the archive is in its unzipped copy)
                using IDisposable uses = folderUses is null ? new NoUses() : await folderUses.UseAllAroundAsync([job.PhysicalPath], job.Work);
                outcome = await UnzipAsync(job, stopping);
            }
            finally
            {
                _ = _oneAtATime.Release();
            }
        }
        catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            // The app stops: its entry still says it is to be unzipped, which starts it again
            isLeftForNextStart = true;
        }
        catch (OperationCanceledException) when (job.Work.IsStoppedBySwitch)
        {
            // Storage operations were switched off: its entry still says it is to be unzipped, and it waits until they are on again
            startsAgain = true;
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // Cancelled: it stays a file, without the mark (what was unzipped of it is deleted already)
            await MarkCancelledAsync(job);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Unzipping the uploaded archive {path} failed", job.PhysicalPath);
            broken = true;
            job.FailedAs = Operations.OperationEnd.ReasonOf(e);
        }
        finally
        {
            if (!startsAgain && !isLeftForNextStart)
                choices.Forget(job.PhysicalPath);
            if (outcome is not null)
                Remember(job.PhysicalPath, outcome);
            // (Without an outcome, and not broken: cancelled, the app stopping, or the archive gone meanwhile)
            job.Operation?.EndAs(broken || outcome?.Error is not null
                ? new Operations.OperationEnd(Operations.OperationOutcome.Failed, job.FailedAs)
                : new Operations.OperationEnd(outcome is null ? Operations.OperationOutcome.Stopped : Operations.OperationOutcome.Done)
                    { Entries = outcome is null ? null : job.Entries });
            _ = _jobs.TryRemove(job.PhysicalPath, out _);
            job.Operation?.Dispose();
            job.Work.Dispose();
            if (startsAgain)
                Start(job.PhysicalPath, job.User);
        }
    }

    private async Task<UnzipOutcome?> UnzipAsync(Job job, CancellationToken stopping)
    {
        string name = Path.GetFileName(job.PhysicalPath);
        string directory = Path.GetDirectoryName(job.PhysicalPath)!;
        if (!File.Exists(job.PhysicalPath) || !IsPending(directory, name))
            return null;

        string staging = Path.Combine(locations.TempDirectoryFor(directory, StagingKind), Guid.NewGuid().ToString("N"));
        string? error;
        job.Work.Begin(WorkPhases.Measuring);
        try
        {
            if (UploadedArchives.FormatOf(name) is not { } format)
                error = texts.NotAnArchive;
            else if (await Task.Run(() => UploadedArchives.WhyNotUnzippable(job.PhysicalPath, format, name, texts), stopping) is { } why)
                error = why;
            else
            {
                (int entries, long declared) = await Task.Run(() => UploadedArchives.DeclaredSize(job.PhysicalPath, format), stopping);
                job.Entries = entries;
                job.Work.Begin(WorkPhases.Unzipping, entries, declared);
                UnzipChoice? choice = choices.Of(job.PhysicalPath);
                int leftOut = await Task.Run(() => UploadedArchives.Extract(job.PhysicalPath, format, staging, name, limits, texts, nameTexts,
                    job.Work, choice?.OwnFiles), stopping);
                // What it says about its directories is checked before any of it is in place, with what the user had unlocked
                using IDisposable unlocked = passwordLocks.WithUnlocks(choice?.Unlocks ?? (_ => false));
                IReadOnlyList<string> ownFilesLeftOut = await Task.Run(() => incomingOwnFiles.Prepare(choice?.User ?? job.User,
                    UploadedArchives.ContentsOf(staging), path.ToVirtualPath(Path.Combine(directory, FolderNameOf(name))),
                    choice?.OwnFiles ?? IncomingOwnFiles.Unasked), stopping);
                // On the disk before the archive is deleted, which is all there is of it otherwise
                job.Work.Begin(WorkPhases.Placing, DiskEntries.CountFiles(staging));
                await Task.Run(() => DurableFiles.FlushTree(staging, job.Work), stopping);
                return await PutInPlaceAsync(job, staging, choice) is { } placed
                    ? placed with { LeftOut = leftOut, OwnFilesLeftOut = ownFilesLeftOut } : null;
            }
        }
        catch (UploadRefusedException e)
        {
            error = e.Message;
        }
        catch (ArchiveUnreadableException)
        {
            job.FailedAs = Operations.OperationReason.Damaged;
            error = texts.ArchiveDamaged(name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Unzipping the uploaded archive {path} failed", job.PhysicalPath);
            job.FailedAs = Operations.OperationEnd.ReasonOf(e);
            error = texts.UnzipFailed(name);
        }
        finally
        {
            DeleteStaging(staging);
        }

        await MarkFailedAsync(job, error);
        return new UnzipOutcome(null, 0, error);
    }

    /// <summary>
    /// Puts what was unzipped in place of the archive, under the lock, as an upload puts its file: with the next free "name (n)". Null if the
    /// archive is gone, or no longer to be unzipped.
    /// </summary>
    private async Task<UnzipOutcome?> PutInPlaceAsync(Job job, string staging, UnzipChoice? choice)
    {
        string name = Path.GetFileName(job.PhysicalPath);
        string folderName = FolderNameOf(name);
        // What the archive holds goes in, without the one folder around all of it (photos.zip with photos/ in it is photos, not photos/photos)
        string contents = UploadedArchives.ContentsOf(staging);
        // The longest path in it, to check the paths it gets (relative, from the folder on)
        int longestInside = Directory.EnumerateFileSystemEntries(contents, "*", SearchOption.AllDirectories)
            .Select(entry => Encoding.UTF8.GetByteCount("/" + Path.GetRelativePath(contents, entry).Replace('\\', '/')))
            .DefaultIfEmpty(0).Max();
        OwnFile[] ownFiles = [.. OwnFileIndex.Walk(contents, isLocationRoot: false).Select(file => OwnFile.Of(file.Name)!).Distinct()];

        string archivePath;
        string finalPath;
        using (await entryLocks.EnterAsync(LockedPaths(job), job.Work))
        {
            // The folder may have been made an archived folder meanwhile: then the archive is in its unzipped copy now
            string directory = archives?.WhereItIsNow(Path.GetDirectoryName(job.PhysicalPath)!) ?? Path.GetDirectoryName(job.PhysicalPath)!;
            archivePath = Path.Combine(directory, name);
            if (!File.Exists(archivePath) || !IsPending(directory, name))
                return null;

            job.Work.Finish();
            string finalName = folderName;
            for (int n = 1; ; n++)
            {
                finalPath = Path.Combine(directory, finalName);
                string? tooLong = Encoding.UTF8.GetByteCount(finalName) > NewNames.MaxNameBytes
                    ? texts.NumberedNameTooLong(folderName, NewNames.MaxNameBytes)
                    : Encoding.UTF8.GetByteCount(locations.ToVirtualPath(finalPath)) + longestInside > limits.MaxPathBytes
                        ? nameTexts.PathTooLong(path.ToVirtualPath(finalPath) + "/…", limits.MaxPathBytes)
                        : null;
                if (tooLong is not null)
                    throw new UploadRefusedException(StatusCodes.Status400BadRequest, tooLong);

                if (newEntryLocks.IsFree(finalPath))
                {
                    // Asked again now that nothing can change it: whoever may no longer set such things here doesn't by this either
                    if (choice?.User is { } user && ownFiles.Select(file => incomingOwnFiles.WhyNot(user, finalPath, file)).OfType<string>().FirstOrDefault()
                        is { } why)
                        throw new UploadRefusedException(StatusCodes.Status403Forbidden, why);
                    try
                    {
                        // (What says nothing of its own has the permissions of the folder it is in)
                        Directory.Move(contents, finalPath);
                        // (For the index: that it has none is then known too)
                        configs.TreeChanged(finalPath);
                        break;
                    }
                    catch (IOException) when (Path.Exists(finalPath))
                    {
                        // Made outside of the app in the meantime: on to the next name
                    }
                }

                finalName = $"{folderName} ({n})";
            }

            DurableFiles.FlushDirectory(directory);
            // Below an onLowestLevel folder, the folders that hold files now are archived right away. Before the archive goes: as long as it is
            // to be unzipped, the folder around it isn't the lowest level, and what was unzipped is archived by itself
            if (reconciler is not null)
                await reconciler.ArchiveLowestLevelAfterChangeAsync(finalPath);
            File.Delete(archivePath);
            configs.FileRemoved(directory, name);
        }

        history.AfterChange(job.User, [archivePath, finalPath, .. configs.SettingsPathsOf(Path.GetDirectoryName(archivePath)!)],
            HistoryChangeKind.Change);
        return new UnzipOutcome(path.ToVirtualPath(finalPath), 0, null);
    }

    /// <summary>The archive, and the settings of its directory, whose entry for it changes (or all of the directory: <see cref="NewEntryLocks"/>).</summary>
    private string[] LockedPaths(Job job) => [job.PhysicalPath, newEntryLocks.PathFor(Path.GetDirectoryName(job.PhysicalPath)!)];

    /// <summary>Its entry says why it failed (if it is still there and to be unzipped).</summary>
    private async Task MarkFailedAsync(Job job, string error)
    {
        string name = Path.GetFileName(job.PhysicalPath);
        string configPath;
        using (await entryLocks.EnterAsync(LockedPaths(job)))
        {
            string directory = archives?.WhereItIsNow(Path.GetDirectoryName(job.PhysicalPath)!) ?? Path.GetDirectoryName(job.PhysicalPath)!;
            if (!File.Exists(Path.Combine(directory, name)) || !IsPending(directory, name))
                return;
            configs.UnzipFailed(directory, name, error);
            configPath = configs.ConfigPathOf(directory);
        }
        history.AfterChange(job.User, [configPath], HistoryChangeKind.Change);
    }

    /// <summary>Its entry no longer says it is to be unzipped (if it is still there): it is a file like any other.</summary>
    private async Task MarkCancelledAsync(Job job)
    {
        string name = Path.GetFileName(job.PhysicalPath);
        string configPath;
        using (await entryLocks.EnterAsync(LockedPaths(job)))
        {
            string directory = archives?.WhereItIsNow(Path.GetDirectoryName(job.PhysicalPath)!) ?? Path.GetDirectoryName(job.PhysicalPath)!;
            if (!File.Exists(Path.Combine(directory, name)) || !IsPending(directory, name))
                return;
            configs.UnzipCancelled(directory, name);
            configPath = configs.ConfigPathOf(directory);
        }
        history.AfterChange(job.User, [configPath], HistoryChangeKind.Change);
    }

    private bool IsPending(string physicalDirectory, string name)
        => configs.Get(physicalDirectory).Config?.FindFile(name)?.UnzipPending == true;

    /// <summary>The name of the folder an archive is unzipped into: its own without the extension (or with it, if that leaves nothing).</summary>
    public static string FolderNameOf(string archiveName)
        => Path.GetFileNameWithoutExtension(archiveName) is var stem && PathService.IsValid(stem) ? stem : archiveName + " unzipped";

    private void Remember(string physicalPath, UnzipOutcome outcome)
    {
        DateTime now = DateTime.UtcNow;
        foreach ((string key, (UnzipOutcome _, DateTime at)) in _outcomes)
            if (now - at > KeepOutcomes)
                _ = _outcomes.TryRemove(key, out _);
        _outcomes[physicalPath] = (outcome, now);
    }

    private void DeleteStaging(string staging)
    {
        try
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Deleted at the next start (ClearLeftovers)
            logger.LogWarning(e, "Could not delete {staging}", staging);
        }
    }

    private sealed class NoUses : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
