using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Makes a folder an archived one, and an ordinary one again (docs/development/zipped-folders.md).
/// </summary>
public sealed class ArchivingSwitch(EntryLocations locations, FolderConfigStore configs, FolderArchiver archiver,
    ArchiveSettingsResolver resolver, EntryLocks entryLocks, FolderStates states, ArchivedFolders archives,
    FolderPasswords folderPasswords, UnzippedCopies copies, FolderProblemFinder problemFinder, FolderZipper zipper,
    FolderContentsMover contentsMover, StorageOperations operations, IHostApplicationLifetime lifetime, ILogger<ArchivingSwitch> logger)
{
    /// <summary>
    /// Makes the folder (whose configuration now says <c>"archive": { "enabled": true }</c>) an archived one: everything in it becomes its
    /// unzipped copy, which is mounted where it was, and zipped once it isn't used for a while. In one step that either happens or doesn't
    /// (the folder is renamed into the copy), then its configuration is put back where the folder was. Under the lock of the folder
    /// (<see cref="EntryLocks"/>): the caller's, or taken if no other operation holds it.
    /// </summary>
    /// <param name="waits">
    /// Whether a folder that is being zipped or unzipped (its own, or one inside it) is waited for, or it is left for the next time at once
    /// (the job, which waits for nothing: a zipping can take hours).
    /// </param>
    /// <exception cref="IOException">
    /// If the folder can't be moved (a file of it is open, on Windows), another operation holds it, or (without <paramref name="waits"/>) it
    /// is busy. Nothing changed then.
    /// </exception>
    public async Task ConvertAsync(string folderPath, bool waits = true)
    {
        string folder = Normalize(folderPath);
        using IDisposable held = entryLocks.TryEnter(folder) ?? throw new IOException($"{folder} is in use by another operation.");
        FolderState state = states.StateOf(folder);
        if (!await state.Gate.WaitAsync(waits ? Timeout.InfiniteTimeSpan : TimeSpan.Zero))
            throw new IOException($"{folder} is being zipped or unzipped.");
        try
        {
            if (archives.MountedAt(folder) is not null || ArchivedFolders.ArchiveFileOf(folder) is not null)
                return;
            // (It was found without its lock: an upload that is to be unzipped may only now say so, or a folder in it be archived)
            if (!archives.IsArchived(folder))
                return;

            // Archived folders unzipped inside it are zipped first: they are mounted where it is now
            foreach (EntryLocation inner in locations.UnzippedArchives.Where(archive => IsSameOrInside(archive.MountPath!, folder)).ToList())
                if (await zipper.ZipAsync(inner.MountPath!, onlyIfIdle: false, stopsWhenOpened: false, lifetime.ApplicationStopping,
                        waits: waits) is { IsDone: false } && !waits)
                    throw new IOException($"{inner.MountPath} in {folder} is in use, being zipped or unzipped.");

            ArchivedFolder archived = archives.FolderOf(folder);
            // (Where its copy goes may be a directory that was only on the way to the copies of those inside it)
            if (!locations.UnzippedArchives.Any(archive => IsSameOrInside(archive.PhysicalPath, archived.UnzippedDirectory)))
                DiskEntries.DeleteIfOnlyDirectories(archived.UnzippedDirectory);
            if (Directory.Exists(archived.UnzippedDirectory))
                throw new IOException($"{archived.UnzippedDirectory} is there already.");

            _ = Directory.CreateDirectory(Path.GetDirectoryName(archived.UnzippedDirectory)!);
            Directory.Move(folder, archived.UnzippedDirectory);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(archived.UnzippedDirectory)!);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(folder)!);
            PutBackConfiguration(folder, archived.UnzippedDirectory);

            _ = copies.Mount(folder, archived.UnzippedDirectory, state);
        }
        finally
        {
            _ = state.Gate.Release();
        }
    }

    /// <summary>
    /// After the folder was renamed into its unzipped copy (by <see cref="ConvertAsync"/>, or before a crash): the folder is made again, with its
    /// own files (its settings), which stay next to the archive. (The permissions first: the folder is never there without them.)
    /// </summary>
    internal void PutBackConfiguration(string folder, string unzipped)
    {
        _ = Directory.CreateDirectory(folder);
        foreach (string ownFile in OwnFile.Names)
        {
            string inCopy = Path.Combine(unzipped, ownFile);
            string outside = Path.Combine(folder, ownFile);
            if (File.Exists(inCopy) && !File.Exists(outside))
                File.Move(inCopy, outside);
        }
        DurableFiles.FlushDirectory(folder);
        // (What was in it is in its copy now, which mounting it walks)
        configs.TreeChanged(folder);
    }

    /// <summary>
    /// Makes an archived folder whose archiving is turned off (its configuration, or the one above that archived it, says so now) an ordinary
    /// folder again: its contents go back into it, its archive is deleted, and its own history is set aside (<see cref="UnzippedCopies.ArchivedHistoryName"/>),
    /// as it can't be part of the history of the folders around it. Archived folders inside it stay archived (they go along as they are).
    /// An operation of its own (docs/development/storage-operations.md, Turning archiving off): asked for by a user, in the list at once; by the
    /// app, once nothing keeps it from being done. Under the lock of the folder (<see cref="EntryLocks"/>): the caller's, or taken if no other
    /// operation holds it.
    /// </summary>
    /// <remarks>
    /// Never loses anything: a marker naming the folder is written first, then the unzipped copy is renamed into the work directory next to it
    /// (or the archive unzipped there), and from then on that copy is what counts. What follows (moving the entries into the folder one by
    /// one, then deleting the archive and setting the history aside) is finished at the next start if the app stops
    /// (<see cref="ArchivedFolderRecovery.RecoverAsync"/>). If an entry can't be moved, all of it is put back, and the copy is the folder's unzipped one.
    /// </remarks>
    /// <param name="waits">
    /// Whether what uses it is waited for (30 s at most), and a zipping or unzipping of it or of one inside it, or it is left for the next time
    /// at once (the job, which waits for nothing: a zipping can take hours).
    /// </param>
    /// <param name="context">The batch it is one of, if it is turned off with others.</param>
    /// <param name="operationId">The id the page that waits for it knows it by (<see cref="StorageOperations.IdNamedBy"/>).</param>
    /// <returns>
    /// Done if it is an ordinary folder now. Otherwise nothing changed: it is still archived as the configurations say, or that can't be told
    /// (an invalid one), something uses it, it needs attention, what is in it can't go back (<see cref="NamesTakenIn"/>), or it was cancelled.
    /// </returns>
    public async Task<OperationEnd> TurnOffAsync(string folderPath, bool waits = true, OperationContext? context = null, Guid? operationId = null)
    {
        string folder = Normalize(folderPath);
        OperationEnd end = await TurnOffFolderAsync(folder, waits, context, operationId);
        // (Where no operation of the batch was begun for it)
        context?.Batch?.EndedElsewhere(folder, end);
        return end;
    }

    private static OperationEnd StillArchived { get; } = new(OperationOutcome.Stopped);

    private static OperationEnd InUse { get; } = new(OperationOutcome.Stopped, OperationReason.InUse);

    private async Task<OperationEnd> TurnOffFolderAsync(string folder, bool waits, OperationContext? context, Guid? operationId)
    {
        // (Never the root or a bridge, whatever else says so: they are never archived)
        if (resolver.IsLocationRoot(folder) || archives.IsLocation(folder))
            return StillArchived;
        using IDisposable? held = entryLocks.TryEnter(folder);
        if (held is null)
            return InUse;
        // Nothing to do, and so no operation (looked at again once it is its turn)
        if (NothingToDo(folder) is { } nothingToDo)
            return nothingToDo;

        FolderState state = states.StateOf(folder);
        using WorkProgress work = new(WorkSteps.TurningOff, lifetime.ApplicationStopping);
        RunningOperation Begin() => operations.Begin(OperationKind.TurningOff, folder, work, context: context, announced: false,
            id: operationId, entries: [new OperationEntry(locations.ToVirtualPath(folder))]);
        // Asked for by a user: in the list at once, also while it waits. The app's once everything is checked (below)
        RunningOperation? operation = operations.IsAskedFor ? Begin() : null;
        OperationEnd end = StillArchived;
        bool holdsGate = false;
        try
        {
            if (waits)
                await FolderStates.EnterGateAsync(state, work);
            else if (!state.Gate.Wait(0))
                return end = InUse;
            holdsGate = true;
            Volatile.Write(ref state.HeldBy, work);
            if (NothingToDo(folder) is { } changedMeanwhile)
                return end = changedMeanwhile;

            // Those unzipped inside it are zipped first: their copies are in its copy's _/temp, which doesn't go along
            work.Begin(WorkPhases.ZippingInside);
            if (archives.MountedAt(folder) is { } copy)
                foreach (EntryLocation inner in archives.UnzippedInside(copy))
                    if (await zipper.ZipAsync(inner.MountPath!, onlyIfIdle: false, stopsWhenOpened: false, work.Token, waits,
                            OperationContext.For(operation?.Operation)) is { IsDone: false } notZipped)
                    {
                        // (Stopped, as this was cancelled)
                        work.ThrowIfCancelled();
                        return end = notZipped.Outcome == OperationOutcome.Failed ? notZipped : InUse;
                    }

            // Nothing may use it while its entries move (an open file can't be moved, on Windows)
            DateTime giveUp = DateTime.UtcNow + FolderStates.MaxWaitForUses;
            if (Volatile.Read(ref state.Users) > 0)
                work.BeginWaiting(WorkPhases.InUse);
            while (Volatile.Read(ref state.Users) > 0)
            {
                work.ThrowIfCancelled();
                if (!waits || DateTime.UtcNow > giveUp)
                    return end = InUse;
                await Task.Delay(20);
            }
            work.EndWaiting();

            ArchivedFolder archived = archives.FolderOf(folder);
            if (WhyItCantGoBack(folder, state, archived) is { } refused)
                return end = refused;

            // From here on there is work to do
            operation ??= Begin();
            operation.Announce();
            work.ThrowIfCancelled();
            // (The configuration says already that it isn't archived)
            Volatile.Write(ref state.IsMoving, true);
            return end = await PutBackAsync(folder, state, archived, work);
        }
        catch (OperationCanceledException) when (work.Token.IsCancellationRequested)
        {
            // Before anything was moved: it is as it was
            logger.LogInformation("Stopped turning off archiving of {folder} ({why}); it stays archived", folder,
                work.IsCancelled ? "cancelled" : "the app stops");
            return end = work.IsStoppedBySwitch ? new OperationEnd(OperationOutcome.Stopped, OperationReason.SwitchedOff)
                : work.IsCancelled ? new OperationEnd(OperationOutcome.Stopped, OperationReason.Cancelled) : StillArchived;
        }
        finally
        {
            // (Only the job skips one that someone cancelled: what was asked for, or the start, tries again)
            if (end.IsDone || (work.IsCancelled && !work.IsStoppedBySwitch))
                state.TurningOffCancelled = work.IsCancelled;
            state.LastTurningOffFailure = end.IsDone ? null : end.Outcome == OperationOutcome.Failed ? end.Reason : state.LastTurningOffFailure;
            operation?.EndAs(end);
            operation?.Dispose();
            if (holdsGate)
            {
                Volatile.Write(ref state.IsMoving, false);
                _ = problemFinder.Look(folder, state);
                FolderStates.LeaveGate(state);
            }
        }
    }

    /// <summary>
    /// Null if the folder (physical) is to be turned off now. Otherwise how that ends without anything to do: done if it isn't archived (any
    /// more), not if the configurations say it is (and it doesn't give way to those in it), or can't tell.
    /// </summary>
    private OperationEnd? NothingToDo(string folder)
    {
        // (One with an archive besides other entries is an ordinary one, which an admin decides about)
        if (!resolver.IsArchivedOnDisk(folder) || archives.IsOrdinaryWithArchive(folder))
            return new OperationEnd(OperationOutcome.Done);
        return resolver.Resolve(folder) is { IsCertain: true, Settings: null } || resolver.GivesWay(folder) ? null : StillArchived;
    }

    /// <summary>
    /// Whether nothing keeps the folder (physical) from being turned off now, as far as can be told without its gate: for the app, which begins
    /// an operation only for those, and tries the others the next time.
    /// </summary>
    internal bool NothingKeepsFromTurningOff(string folderPath)
    {
        string folder = Normalize(folderPath);
        using IDisposable? held = entryLocks.TryEnter(folder);
        FolderState state = states.StateOf(folder);
        return held is not null && state.Gate.CurrentCount > 0 && Volatile.Read(ref state.Users) == 0
               && problemFinder.ProblemAgainstTurningOff(folder) is null;
    }

    /// <summary>Whether a user cancelled turning off the folder (physical), and the job leaves it for the next start.</summary>
    internal bool WasCancelled(string folderPath) => states.StateOf(Normalize(folderPath)).TurningOffCancelled;

    /// <summary>Why turning off the folder (physical) failed the last time, until it works: the job tries again, which isn't told anew.</summary>
    internal OperationReason? LastFailureOf(string folderPath) => states.StateOf(Normalize(folderPath)).LastTurningOffFailure;

    /// <summary>What keeps what is in the folder from going back into it, found before anything is moved; null if nothing does.</summary>
    private OperationEnd? WhyItCantGoBack(string folder, FolderState state, ArchivedFolder archived)
    {
        try
        {
            // What is next to its archive, and an archive that was put there meanwhile, would be taken for what was archived
            if (problemFinder.Look(folder, state).FirstOrDefault(problem => problem.Forbids(FolderChange.TurningOff)
                                                             && problem.Kind != FolderProblemKind.ArchiveNotTurnedOn) is { } problem)
            {
                logger.LogWarning("Archiving of {folder} can't be turned off before its problem is solved: {problem}", folder, problem.Kind);
                return new OperationEnd(OperationOutcome.Stopped, OperationReason.NeedsAttention);
            }
            if (NamesTakenIn(folder, archived) is { Count: > 0 } taken)
            {
                logger.LogWarning("Archiving of {folder} can't be turned off: these are in its archive (or unzipped copy) and next to it: {names}",
                    folder, string.Join(", ", taken));
                return new OperationEnd(OperationOutcome.Failed, OperationReason.NeedsAttention);
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not turn off archiving of {folder}, as what is in it can't be listed; it stays archived", folder);
            state.CouldNotBeTurnedOff = true;
            return OperationEnd.Failed(e);
        }
    }

    /// <summary>
    /// Puts what is in the folder's unzipped copy, or its archive, back into it. Once that is in the work directory next to its marker, it can't
    /// be cancelled any more (<see cref="WorkProgress.Finish"/>).
    /// </summary>
    private async Task<OperationEnd> PutBackAsync(string folder, FolderState state, ArchivedFolder archived, WorkProgress work)
    {
        EntryLocation location = locations.LocationOf(folder) ?? locations.Root;
        (string staging, string marker) = FolderContentsMover.MarkTurningOff(location, folder, archived, FolderContentsMover.MarkerExtension);

        EntryLocation? mounted = archives.MountedAt(folder);
        if (mounted is not null)
            copies.Unmount(mounted);
        try
        {
            // The copy counts if it is there (also one a crash left, not mounted); otherwise the archive is unzipped into place
            if (Directory.Exists(archived.UnzippedDirectory))
            {
                work.Begin(WorkPhases.Placing);
                work.Finish();
                Directory.Move(archived.UnzippedDirectory, staging);
                DurableFiles.FlushDirectory(Path.GetDirectoryName(archived.UnzippedDirectory)!);
                DurableFiles.FlushDirectory(Path.GetDirectoryName(staging)!);
            }
            else
            {
                _ = await archiver.UnzipAsync(archived with { UnzippedDirectory = staging }, folderPasswords.PasswordToUnzip(folder, archived), work);
            }
        }
        catch (Exception e)
        {
            // Nothing was moved: it is as it was
            if (mounted is not null && Directory.Exists(archived.UnzippedDirectory))
                _ = copies.Mount(folder, archived.UnzippedDirectory, state);
            File.Delete(marker);
            if (e is OperationCanceledException && work.Token.IsCancellationRequested)
                throw;
            logger.LogError(e, "Could not turn off archiving of {folder}; it stays archived", folder);
            state.CouldNotBeTurnedOff = true;
            return OperationEnd.Failed(e);
        }

        work.Begin(WorkPhases.MovingBack);
        if (!contentsMover.TryMoveInto(folder, staging, numbersTaken: false, work))
        {
            // Everything is in staging again: it is the unzipped copy now (also of one that was zipped), and counts
            _ = Directory.CreateDirectory(Path.GetDirectoryName(archived.UnzippedDirectory)!);
            Directory.Move(staging, archived.UnzippedDirectory);
            DurableFiles.FlushDirectory(Path.GetDirectoryName(archived.UnzippedDirectory)!);
            _ = copies.Mount(folder, archived.UnzippedDirectory, state);
            File.Delete(marker);
            return new OperationEnd(OperationOutcome.Failed, OperationReason.InUse);
        }
        int entries = work.Status.TotalFiles;
        contentsMover.FinishTurningOff(location, folder, staging, marker);
        logger.LogInformation("Turned off archiving of /{folder}", locations.ToVirtualPath(folder));
        state.CouldNotBeTurnedOff = false;
        return new OperationEnd(OperationOutcome.Done) { Entries = entries };
    }

    /// <summary>
    /// The names that are both in the folder (physical), next to its archive, and in its unzipped copy or archive: turning archiving off can't
    /// put those back where they were. Found before anything is moved.
    /// </summary>
    /// <exception cref="IOException">If the archive can't be read, or its password isn't known.</exception>
    public List<string> NamesTakenIn(string folderPath) => NamesTakenIn(Normalize(folderPath), archives.FolderOf(folderPath));

    private List<string> NamesTakenIn(string folder, ArchivedFolder archived)
    {
        List<string> nextToIt = [.. Directory.EnumerateFileSystemEntries(folder).Select(path => Path.GetFileName(path))
            .Where(name => !ArchivedFolder.IsArchiveFileName(name))];
        // (Its configuration alone, as almost always: the copy doesn't have one. An archive not made by the app may.)
        IEnumerable<string> inIt = Directory.Exists(archived.UnzippedDirectory)
            ? Directory.EnumerateFileSystemEntries(archived.UnzippedDirectory).Select(path => Path.GetFileName(path))
            : ArchiveReading.TopLevelNames(archived.ArchivePath, archived.Format, folderPasswords.PasswordToUnzip(folder, archived));
        return [.. inIt.Where(name => name != PathService.ReservedName).Intersect(nextToIt, StringComparer.OrdinalIgnoreCase)];
    }
}
