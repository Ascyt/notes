using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Unzips archived folders when something needs what is in them, as operations of the list. Holds the gate of the folder meanwhile, so that it is
/// unzipped once, however many requests ask for it. How it is done on disk, so that nothing is lost, is in <see cref="FolderArchiver"/>.
/// </summary>
public sealed class FolderUnzipper(FolderArchiver archiver, FolderStates states, ArchivedFolders archives, FolderPasswords folderPasswords, UnzippedCopies copies,
    FolderProblemFinder problemFinder, IHostApplicationLifetime lifetime, ILogger<FolderUnzipper> logger,
    StorageOperations? operations = null)
{
    /// <summary>Unzips the archived folder (its physical path), or joins the unzipping that runs already.</summary>
    /// <param name="context">What it is unzipped for, or with, if it isn't asked for on its own.</param>
    public UnzipJob Unzip(string folderPath, OperationContext? context = null)
    {
        FolderState state = states.StateOf(folderPath);
        // While it is written it looks zipped (it isn't mounted): stopped, its copy is mounted again, and there is nothing left to unzip
        Volatile.Read(ref state.Zipping)?.StopBecauseOpened();
        lock (state)
        {
            if (state.Unzipping is { Finished.IsCompleted: false } running)
            {
                running.IsShared = true;
                return running;
            }

            UnzipJob job = new(lifetime.ApplicationStopping);
            // (In the list of operations while it runs; who started it is the user of the request that needs it. Announced once there is
            // something to unzip. It stops with what it is a part of, unless something else waits for it too by then.)
            RunningOperation? operation = operations?.Begin(OperationKind.Unzipping, folderPath, job.Work, context: context, announced: false,
                isNeededElsewhere: () => job.IsShared);
            job.Finished = Task.Run(async () =>
            {
                using (job.Work)
                using (operation)
                    return await UnzipAsync(folderPath, state, job, operation);
            });
            state.Unzipping = job;
            return job;
        }
    }

    /// <returns>Why it isn't unzipped, or null.</returns>
    private async Task<string?> UnzipAsync(string folderPath, FolderState state, UnzipJob job, RunningOperation? operation)
    {
        bool hasGate = false;
        try
        {
            await FolderStates.EnterGateAsync(state, job.Work);
            hasGate = true;
            Volatile.Write(ref state.HeldBy, job.Work);
            if (archives.MountedAt(folderPath) is not null)
                return null;
            // (Its archiving was turned off while this waited: what was in it is in the folder now)
            if (!archives.IsArchived(folderPath) && ArchivedFolders.ArchiveFileOf(folderPath) is null)
                return null;

            ArchivedFolder folder = archives.FolderOf(folderPath);
            // (A copy left by a crash, not mounted yet, is what the folder holds: it is mounted as it is)
            if (archiver.Recover(folder) != ArchivedFolderState.Unzipped)
            {
                string? password = Interlocked.Exchange(ref state.TypedPassword, null);
                // (Tried before, and nothing changed since: unpacking it again would only fail again)
                if (password is null && problemFinder.IsKnownNotToOpen(Normalize(folderPath), state) is not null)
                {
                    operation?.EndAs(new OperationEnd(OperationOutcome.Stopped, OperationReason.NeedsAttention));
                    return $"The archive of {folderPath} can't be opened.";
                }
                // An encrypted archive needs the password of the folder that set it up, known since someone unlocked it
                try
                {
                    password ??= folderPasswords.PasswordToOpen(folderPath, folder);
                }
                catch (ArchivePasswordNeededException e)
                {
                    job.NeedsPasswordOf = e.Protection.PhysicalPath;
                    operation?.EndAs(new OperationEnd(OperationOutcome.Stopped, OperationReason.NeedsPassword));
                    return e.Message;
                }
                catch (ArchiveUnreadableException e)
                {
                    // (Nobody is asked for a password that can't help)
                    RememberUnopened(password: null);
                    logger.LogError(e, "The archive of {folder} can't be opened: {why}", folderPath, state.Unopened?.Kind);
                    operation?.EndAs(new OperationEnd(OperationOutcome.Failed, OperationReason.Damaged));
                    return e.Message;
                }
                operation?.Announce();
                long? archived = SizeOf(folder.ArchivePath);
                long unzipped;
                try
                {
                    unzipped = await archiver.UnzipAsync(folder, password, job.Work);
                }
                catch (ArchiveUnreadableException)
                {
                    RememberUnopened(password);
                    throw;
                }
                (state.Unopened, state.CouldNotBeTurnedOff) = (null, false);
                operation?.EndAs(new OperationEnd(OperationOutcome.Done) { BytesBefore = archived, BytesAfter = unzipped });
            }

            copies.Mount(folderPath, folder.UnzippedDirectory, state);
            return null;

            // One whose archiving is turned off can't be turned off either then: that is what needs attention
            void RememberUnopened(string? password)
            {
                if (archives.IsArchived(folderPath))
                    problemFinder.RememberUnopened(Normalize(folderPath), state, folder, password);
                else
                    state.CouldNotBeTurnedOff = true;
            }
        }
        catch (OperationCanceledException) when (job.Work.IsCancelled && !lifetime.ApplicationStopping.IsCancellationRequested)
        {
            logger.LogInformation("Unzipping the archived folder {folder} was cancelled", folderPath);
            operation?.EndAs(OperationOutcome.Stopped);
            return "Cancelled.";
        }
        catch (Exception e)
        {
            logger.LogError(e, "Could not unzip the archived folder {folder}", folderPath);
            operation?.EndAs(OperationEnd.Failed(e));
            return e.Message;
        }
        finally
        {
            if (hasGate)
            {
                _ = problemFinder.Look(Normalize(folderPath), state);
                FolderStates.LeaveGate(state);
            }
        }
    }

    /// <summary>How large the file is, or null if it isn't there (only for telling what came of it: nothing fails over it).</summary>
    internal static long? SizeOf(string file)
        => new FileInfo(file) is { Exists: true } info ? info.Length : null;

    /// <summary>
    /// Unzips every zipped archived folder that is one of the entries or inside them (also those found inside the ones it unzips), that
    /// <paramref name="mayUnzip"/> allows: before what is in them is checked as a whole (a copy, a move, a delete, a rename). The others
    /// stay zipped, and the check finds what it can't read in them.
    /// </summary>
    /// <param name="partOf">The operation they are unzipped for, if it is one.</param>
    /// <exception cref="IOException">If one can't be unzipped (a damaged archive).</exception>
    /// <exception cref="OperationCanceledException">If <paramref name="partOf"/> was cancelled.</exception>
    public async Task UnzipAllAtOrBelowAsync(IEnumerable<string> physicalPaths, Func<string, bool> mayUnzip, StorageOperation? partOf = null)
    {
        string[] entries = [.. physicalPaths];
        HashSet<string> refused = new(StringComparer.OrdinalIgnoreCase);
        for (;;)
        {
            List<string> zipped = [.. archives.ArchivedAtOrBelow(entries).Where(folder => archives.IsZipped(folder) && !refused.Contains(folder))];
            if (zipped.Count == 0)
                return;
            foreach (string folder in zipped.Where(folder => !mayUnzip(folder)).ToList())
            {
                _ = refused.Add(folder);
                _ = zipped.Remove(folder);
            }
            using OperationBatch? batch = partOf is null && zipped.Count > 0
                ? operations?.BeginBatch(OperationKind.Unzipping, zipped.Select(folder => new BatchItem(folder)))
                : null;
            foreach (string folder in zipped)
            {
                partOf?.Work.ThrowIfCancelled();
                string? failure = await UnzipInAsync(folder, new OperationContext(partOf, batch));
                partOf?.Work.ThrowIfCancelled();
                if (failure is not null)
                    throw new IOException($"{folder} could not be unzipped: {failure}");
            }
        }
    }

    /// <summary>Unzips the folder for (or with) something else. Why it isn't unzipped, or null.</summary>
    internal async Task<string?> UnzipInAsync(string folder, OperationContext context)
    {
        UnzipJob job = Unzip(folder, context);
        if (context.PartOf?.Work is { } outer)
        {
            TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await using CancellationTokenRegistration registration = outer.Token.Register(() => cancelled.TrySetResult());
            // (It stops with what it is for here; one that something else waits for too goes on, and isn't waited for any more)
            if (await Task.WhenAny(job.Finished, cancelled.Task) == cancelled.Task && job.IsShared)
                outer.ThrowIfCancelled();
        }
        string? failure = await job.Finished;
        // (Where it joined an unzipping that ran already, which isn't one of the batch)
        context.Batch?.EndedElsewhere(folder, new OperationEnd(failure is null ? OperationOutcome.Done : OperationOutcome.Failed));
        return failure;
    }
}
