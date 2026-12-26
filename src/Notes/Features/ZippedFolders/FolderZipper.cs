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
/// Zips the unzipped folders again: those that weren't used for a while (<see cref="ArchivesConfig.ZipAfterMinutes"/>), those someone asks for,
/// and those that are moved or deleted. Waits until nothing uses a folder, and holds its gate meanwhile, so nothing new starts to use it. How it is
/// done on disk, so that nothing is lost, is in <see cref="FolderArchiver"/>.
/// </summary>
public sealed class FolderZipper(EntryLocations locations, FolderArchiver archiver,
    ArchiveSettingsResolver resolver, ArchivePasswords passwords, FolderStates states, ArchivedFolders archives,
    FolderPasswords folderPasswords, UnzippedCopies copies, FolderProblemFinder problemFinder, IHostApplicationLifetime lifetime,
    ILogger<FolderZipper> logger, StorageOperations? operations = null)
{
    /// <summary>
    /// Zips the unzipped folder (and those unzipped inside it, first) once nothing uses it, unless <paramref name="onlyIfIdle"/> and it is
    /// in use or was used within <see cref="ArchivesConfig.ZipAfterMinutes"/>. Whether it is zipped now. If zipping fails, the copy stays
    /// mounted (and counts): nothing is lost.
    /// </summary>
    /// <param name="stopsWhenOpened">
    /// Whether opening the folder (a request that needs what is in it) stops it, until the new archive took the old one's place: for zipping
    /// that only saves space (the idle ones, the archive button, the as-is download), not for a move or a delete that waits for it.
    /// </param>
    /// <param name="context">What it is zipped for, or with, if it isn't asked for on its own.</param>
    /// <exception cref="OperationCanceledException">If what it is zipped for was cancelled while this waited for its turn.</exception>
    public async Task<bool> ZipAsync(string folderPath, bool onlyIfIdle = false, bool stopsWhenOpened = false, OperationContext? context = null)
        => (await ZipAsync(folderPath, onlyIfIdle, stopsWhenOpened, context?.PartOf?.Work.Token ?? lifetime.ApplicationStopping, context: context)).IsDone;

    /// <param name="outer">Stops it with the zipping of the folder it is in (opening that one stops this one too).</param>
    /// <param name="waits">
    /// Whether a zipping or unzipping of it (or of one inside it), and what uses it, is waited for; otherwise it isn't zipped then.
    /// </param>
    /// <returns>How it ended: done if it is zipped now (also if it was before).</returns>
    internal async Task<OperationEnd> ZipAsync(string folderPath, bool onlyIfIdle, bool stopsWhenOpened, CancellationToken outer,
        bool waits = true, OperationContext? context = null)
    {
        OperationEnd inUse = new(OperationOutcome.Stopped, OperationReason.InUse);
        FolderState state = states.StateOf(folderPath);
        bool canWait = waits && !onlyIfIdle;
        if ((onlyIfIdle && !states.IsIdle(state)) || (!canWait && !state.Gate.Wait(0)))
        {
            context?.Batch?.EndedElsewhere(folderPath, inUse);
            return inUse;
        }
        if (canWait)
            await FolderStates.EnterGateAsync(state, context?.PartOf?.Work);

        // Nothing to do, and so no operation
        if (archives.MountedAt(folderPath) is not { } location)
        {
            FolderStates.LeaveGate(state);
            OperationEnd zippedAlready = new(OperationOutcome.Done);
            context?.Batch?.EndedElsewhere(folderPath, zippedAlready);
            return zippedAlready;
        }

        using ZipJob job = new(stopsWhenOpened, outer);
        WorkProgress work = job.Work;
        // (In the list of operations while it runs, by the address of its unzipped copy, which is what is at the folder's place now; who started
        // it is the user of the request that asked for it, if any. Announced once nothing uses it any more, and it is written.)
        using RunningOperation? operation = operations?.Begin(OperationKind.Zipping, location.PhysicalPath, work, context: context,
            announced: false);
        OperationEnd end = new(OperationOutcome.Failed);
        try
        {
            Volatile.Write(ref state.HeldBy, work);
            Volatile.Write(ref state.Zipping, job);
            // The rest apart from the caller: it shows as being zipped from here on, and a request that started it (the zip buttons) is
            // answered now, rather than once the history is committed (which may be all of it, for a folder that was just made one)
            await Task.Yield();

            // Those unzipped inside it first: their archives are part of this one
            foreach (EntryLocation inner in archives.UnzippedInside(location))
                if (await ZipAsync(inner.MountPath!, onlyIfIdle, stopsWhenOpened, work.Token, waits,
                        OperationContext.For(operation?.Operation)) is { IsDone: false } notZipped)
                    return end = job.WasOpened ? WasOpened : notZipped;

            // Nothing new starts to use it (the gate is held); what still does is waited for, unless it was only to be zipped while idle. Not
            // forever: a request that uses it may be the one that wants it zipped (a delete asked for from a page inside it).
            DateTime giveUp = DateTime.UtcNow + FolderStates.MaxWaitForUses;
            if (Volatile.Read(ref state.Users) > 0)
                work.BeginWaiting(WorkPhases.InUse);
            while (Volatile.Read(ref state.Users) > 0)
            {
                work.ThrowIfCancelled();
                if (!canWait || DateTime.UtcNow > giveUp)
                    return end = inUse;
                await Task.Delay(20);
            }
            work.EndWaiting();
            work.ThrowIfCancelled();

            return end = await ZipMountedAsync(folderPath, location, state, job, operation);
        }
        catch (OperationCanceledException) when (work.Token.IsCancellationRequested)
        {
            // Before it was written: it stays unzipped as it was
            return end = job.WasOpened ? WasOpened : new OperationEnd(OperationOutcome.Stopped);
        }
        finally
        {
            // (Stopped: it was in use, opened, or cancelled, and stays unzipped as it was)
            operation?.EndAs(end);
            Volatile.Write(ref state.Zipping, null);
            _ = problemFinder.Look(Normalize(folderPath), state);
            FolderStates.LeaveGate(state);
            // (Those inside it are in its archive now)
            if (end.IsDone)
                problemFinder.ForgetProblemsOfGone();
        }
    }

    private static OperationEnd WasOpened { get; } = new(OperationOutcome.Stopped, OperationReason.Opened);

    private static OperationEnd NeedsAttention { get; } = new(OperationOutcome.Stopped, OperationReason.NeedsAttention);

    private async Task<OperationEnd> ZipMountedAsync(string folderPath, EntryLocation location, FolderState state, ZipJob job,
        RunningOperation? operation)
    {
        // An archive that was put there meanwhile is not replaced (nor is there anything to zip, if the copy is gone)
        if (problemFinder.Look(Normalize(folderPath), state).Any(problem => problem.Kind == FolderProblemKind.ArchiveChanged) || archives.MountedAt(folderPath) is null)
            return NeedsAttention;

        // Written in the format and with the compression as configured now: an archive of the other format (the filetype changed) is
        // replaced by it (FolderArchiver deletes it once the new one is in place)
        ArchivedFolder existing = archives.FolderOf(folderPath);
        ResolvedArchive resolved = resolver.Resolve(folderPath);
        ArchiveSettings archive = resolved.Settings ?? ArchiveSettings.Disabled with { Format = existing.Format };

        // Encrypted with the password of the folder that set it up, as long as it is the one its configuration has. Unknown (nobody unlocked
        // it since the app started): it stays unzipped until someone does, rather than being zipped without it
        string? password = null;
        if (archive.Encrypted)
        {
            string passwordFolder = resolved.SettingsFolder ?? Normalize(folderPath);
            password = passwords.PasswordOf(passwordFolder);
            if (password is null)
            {
                logger.LogWarning("The encrypted folder /{folder} stays unzipped until someone unlocks it: its password isn't known now",
                    location.VirtualPath);
                return new OperationEnd(OperationOutcome.Stopped, OperationReason.NeedsPassword);
            }
        }

        string target = Path.Combine(Normalize(folderPath), ArchivedFolder.ArchiveFileName(archive.Format));
        ArchivedFolder folder = archives.FolderOf(Normalize(folderPath), target) with
        {
            FormerArchivePath = ArchivedFolder.ArchivePathsIn(Normalize(folderPath))
                .FirstOrDefault(path => !string.Equals(path, target, StringComparison.OrdinalIgnoreCase) && File.Exists(path)),
            // An archive that wasn't encrypted (encryption was just turned on) is overwritten before it goes, not only deleted
            ShredsReplacedArchives = password is not null && ArchivedFolders.ArchiveFileOf(folderPath) is { } old
                                     && !ArchiveReading.IsEncrypted(old, old.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                                         ? ArchiveFormat.Zip : ArchiveFormat.SevenZip)
        };
        ArchiveCompression compression = folder.Format == ArchiveFormat.SevenZip && archive.Compression == ArchiveCompression.Store
            ? ArchiveCompression.Min
            : folder.Format == ArchiveFormat.Zip && archive.Compression == ArchiveCompression.Min ? ArchiveCompression.Store : archive.Compression;

        operation?.Announce();
        copies.Unmount(location);
        try
        {
            long unzipped = await archiver.ZipAsync(folder, new ArchiveOptions(folder.Format, compression, password), job.Work);
            logger.LogInformation("Zipped the archived folder /{folder}", location.VirtualPath);
            state.LastFailure = null;
            if (password is not null)
                folderPasswords.ForgetPasswordIfUnneeded(resolved.SettingsFolder ?? Normalize(folderPath));
            return new OperationEnd(OperationOutcome.Done) { BytesBefore = unzipped, BytesAfter = FolderUnzipper.SizeOf(folder.ArchivePath) };
        }
        catch (Exception e)
        {
            // The copy is still there and counts (FolderArchiver's promise): it is used as before
            bool isStopped = e is OperationCanceledException && job.Work.Token.IsCancellationRequested;
            if (isStopped)
                logger.LogInformation("Stopped zipping the archived folder /{folder} ({why}); it stays unzipped", location.VirtualPath,
                    job.WasOpened ? "it was opened" : "cancelled, or the app stops");
            else
                logger.LogError(e, "Could not zip the archived folder {folder}; it stays unzipped", folderPath);
            if (Directory.Exists(folder.UnzippedDirectory))
                _ = copies.Mount(folderPath, folder.UnzippedDirectory, state);
            if (e is ArchiveChangedException)
                return NeedsAttention;
            if (!isStopped)
                state.LastFailure = OperationEnd.ReasonOf(e);
            return !isStopped ? OperationEnd.Failed(e) : job.WasOpened ? WasOpened : new OperationEnd(OperationOutcome.Stopped);
        }
    }

    /// <summary>
    /// Zips every unzipped folder that is the entry (physical path, as a request has it) or inside it, waiting for what uses them: before the
    /// entry is renamed, as their copies are mounted where the entry is now. Whether all of them are zipped now.
    /// </summary>
    /// <param name="partOf">The operation they are zipped for, if it is one.</param>
    /// <exception cref="OperationCanceledException">If <paramref name="partOf"/> was cancelled: the rest isn't zipped any more.</exception>
    public async Task<bool> ZipAtOrBelowAsync(string physicalPath, StorageOperation? partOf = null)
    {
        bool all = true;
        foreach (EntryLocation archive in locations.UnzippedArchives
                     .Where(archive => locations.IsSameOrInside(archive.PhysicalPath, physicalPath))
                     .OrderByDescending(archive => archive.PhysicalPath.Length).ToList())
        {
            partOf?.Work.ThrowIfCancelled();
            all &= await ZipAsync(archive.MountPath!, context: OperationContext.For(partOf));
        }
        return all;
    }

    /// <summary>
    /// Zips every archived folder that is one of the entries or inside them, and keeps them zipped (holding their gates) while
    /// <paramref name="action"/> moves or deletes them: they go as their folders, archive and configuration. The entries are given to it as
    /// such folders (<see cref="ArchivedFolders.OuterOf"/>), in the order given.
    /// </summary>
    /// <exception cref="ArchivePasswordNeededException">
    /// If an encrypted one can't be zipped because its password isn't known: nothing was done then.
    /// </exception>
    /// <param name="partOf">The operation they are zipped for, if it is one.</param>
    /// <param name="checkedContents">What was read of those that were zipped already: it holds their gates.</param>
    /// <exception cref="IOException">If one can't be zipped now (something in it is in use): nothing was done then.</exception>
    /// <exception cref="OperationCanceledException">If <paramref name="partOf"/> was cancelled: nothing was done then.</exception>
    public async Task<T> WhileZippedAsync<T>(IReadOnlyList<string> physicalPaths, Func<IReadOnlyList<string>, Task<T>> action,
        StorageOperation? partOf = null, ZippedContents? checkedContents = null)
    {
        List<string> outer = [.. physicalPaths.Select(archives.OuterOf)];
        for (;;)
        {
            // (Rather than waiting for its uses only to find that it can't be zipped)
            if (folderPasswords.UnknownPasswordToZipAtOrBelow(physicalPaths) is { } needed)
                throw new ArchivePasswordNeededException(needed);

            foreach (string path in physicalPaths)
            {
                bool zipped = await ZipAtOrBelowAsync(path, partOf);
                partOf?.Work.ThrowIfCancelled();
                if (!zipped)
                    throw new IOException($"What is unzipped in {path} could not be zipped now.");
            }

            List<FolderState> gates = [];
            try
            {
                // (Their gates in one order, so that two of these never wait for each other)
                foreach (FolderState state in archives.ArchivedAtOrBelow(outer).Order(StringComparer.OrdinalIgnoreCase).Select(states.StateOf)
                             .Where(state => checkedContents?.Holds(state) != true))
                {
                    await FolderStates.EnterGateAsync(state, partOf?.Work);
                    Volatile.Write(ref state.HeldBy, partOf?.Work);
                    gates.Add(state);
                }
                // Unzipped again before its gate was taken: zipped once more
                if (gates.Count > 0 && archives.ArchivedAtOrBelow(outer).Any(folder => archives.MountedAt(folder) is not null))
                    continue;
                return await action(outer);
            }
            finally
            {
                foreach (FolderState state in gates)
                    FolderStates.LeaveGate(state);
                foreach (string passwordFolder in checkedContents?.PasswordFolders ?? [])
                    folderPasswords.ForgetPasswordIfUnneeded(passwordFolder);
            }
        }
    }

    /// <summary>
    /// Zips every unzipped folder that wasn't used for <see cref="ArchivesConfig.ZipAfterMinutes"/> (a background job). Only those that can be
    /// zipped now are begun with at all: one that is in use, or waits for its password, is left for the next time without a word.
    /// </summary>
    public async Task<int> ZipIdleAsync()
    {
        if (operations is { AreSwitchedOn: false })
            return 0;
        // (Only those it would zip: one that is used is looked at when it is opened)
        foreach (string folder in archives.UnzippedFolders().Where(folder => states.IsIdle(states.StateOf(folder))))
            _ = problemFinder.LookForProblems(folder);
        List<EntryLocation> ready = [];
        List<EntryLocation> staysUnzipped = [];
        // The innermost first: an outer one can only be zipped once those inside it are
        foreach (EntryLocation archive in locations.UnzippedArchives.OrderByDescending(archive => archive.PhysicalPath.Length))
            (HoldsOneOf(staysUnzipped, archive) || !CanZipIdle(archive.MountPath!) ? staysUnzipped : ready).Add(archive);
        if (ready.Count == 0)
            return 0;

        int zipped = 0;
        using OperationBatch? batch = operations?.BeginBatch(OperationKind.Zipping,
            ready.Select(archive => new BatchItem(archive.MountPath!, states.StateOf(archive.MountPath!).LastFailure)));
        foreach (EntryLocation archive in ready)
        {
            // (One inside it was opened meanwhile, or failed)
            OperationEnd end = HoldsOneOf(staysUnzipped, archive)
                ? new OperationEnd(OperationOutcome.Stopped, OperationReason.InUse)
                : await ZipIdleAsync(archive.MountPath!, new OperationContext(Batch: batch));
            batch?.EndedElsewhere(archive.MountPath!, end);
            if (end.IsDone)
                zipped++;
            else
                staysUnzipped.Add(archive);
        }
        return zipped;

        static bool HoldsOneOf(List<EntryLocation> archives, EntryLocation outer)
            => archives.Any(inner => IsInside(inner.PhysicalPath, outer.PhysicalPath));
    }

    private async Task<OperationEnd> ZipIdleAsync(string folderPath, OperationContext context)
    {
        OperationEnd end;
        try
        {
            end = await ZipAsync(folderPath, onlyIfIdle: true, stopsWhenOpened: true, lifetime.ApplicationStopping, context: context);
        }
        catch (Exception e)
        {
            // (The others are zipped all the same)
            logger.LogError(e, "Could not zip the archived folder {folder}; it stays unzipped", folderPath);
            end = OperationEnd.Failed(e);
        }
        // (One that was stopped says nothing about whether it would fail again)
        if (end.Outcome == OperationOutcome.Failed)
            states.StateOf(folderPath).LastFailure = end.Reason;
        return end;
    }

    /// <summary>
    /// Whether the unzipped folder could be zipped now, as far as can be told without beginning: not used for a while, not busy, its archive
    /// the one it was unzipped from, and its password known if it is encrypted.
    /// </summary>
    private bool CanZipIdle(string folderPath)
    {
        FolderState state = states.StateOf(folderPath);
        return states.IsIdle(state) && state.Gate.CurrentCount != 0
               && !problemFinder.ProblemsOf(folderPath).Any(problem => problem.Kind is FolderProblemKind.ArchiveChanged or FolderProblemKind.NeedsPassword)
               // (To be an ordinary one again as soon as it can be, rather than zipped with the archived ones in it)
               && (state.TurningOffCancelled || !resolver.IsAroundArchived(folderPath));
    }
}
