using System.Security.Claims;
using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.Passwords;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// What admins do about the problems of a folder (docs/development/storage-operations.md, Directories that need attention). Each is done under the
/// lock of the folder, which the caller holds (<see cref="ProblemHandler"/>), and looks at the disk again first: what was decided about was what the
/// page showed, which <c>found</c> stands for (<see cref="FingerprintOf"/>).
/// </summary>
public sealed class ProblemSolver(EntryLocations locations, FolderConfigStore configs, FolderArchiver archiver,
    ArchiveSettingsResolver resolver, ArchivePasswords passwords, HistoryService history, FolderStates states, ArchivedFolders archives,
    FolderPasswords folderPasswords, UnzippedCopies copies, FolderProblemFinder problemFinder, FolderUses folderUses,
    FolderUnzipper unzipper, FolderContentsMover contentsMover, ILogger<ProblemSolver> logger)
{
    /// <summary>What the problem of the folder (physical) is about, as it is on the disk now: the same as long as none of it changes.</summary>
    /// <exception cref="IOException">If it can't be looked at.</exception>
    public static string FingerprintOf(string folder, FolderProblemKind kind)
        => kind == FolderProblemKind.FilesNextToArchive ? NextToArchive.Read(folder).Fingerprint : KnownArchives.FingerprintOf(folder);

    /// <summary>Whether the folder still has the problem, and it is about what <paramref name="found"/> stands for. For who holds its gate.</summary>
    private bool IsStill(string folder, FolderState state, FolderProblemKind kind, string found)
        => problemFinder.Look(folder, state).Any(problem => problem.Kind == kind) && FingerprintOf(folder, kind) == found;

    /// <summary>
    /// Puts what is next to the archive of the folder (physical) into it, that is into its unzipped copy; a name that is taken there gets a
    /// number. Each is either there or here at any time, also after a crash: they are renamed, one by one.
    /// </summary>
    public async Task<Solving> PutNextToArchiveIntoAsync(string folder, string found, ClaimsPrincipal user, WorkProgress work)
    {
        // (A use, so that it isn't zipped meanwhile)
        using IDisposable use = await folderUses.UseAsync(folder, work);
        if (archives.MountedAt(folder) is not { } mounted)
            return SolvingResult.ChangedSince;
        NextToArchive next = NextToArchive.Read(folder);
        if (next.Entries.Count == 0 || next.Fingerprint != found)
            return SolvingResult.ChangedSince;
        if (next.Links.Count > 0)
            return new Solving(SolvingResult.HoldsLinks, next.Links);

        string copy = mounted.PhysicalPath;
        List<(EntryNextToArchive Entry, string Target)> targets =
            [.. next.Entries.Select(entry => (entry, contentsMover.FreePathIn(copy, entry.Name, entry.IsDirectory)))];
        List<string> changed = [.. targets.Select(target => target.Target), .. configs.SettingsPathsOf(copy)];
        history.BeforeChange(user, changed);
        work.Begin(WorkPhases.MovingEntries, files: targets.Count);
        try
        {
            foreach ((EntryNextToArchive entry, string target) in targets)
            {
                work.ThrowIfCancelled();
                string source = Path.Combine(folder, entry.Name);
                if (entry.IsDirectory)
                {
                    Directory.Move(source, target);
                    configs.TreeChanged(target);
                }
                else
                {
                    File.Move(source, target);
                    configs.FileAdded(copy, Path.GetFileName(target));
                }
                work.Add(files: 1);
            }
        }
        finally
        {
            // (What was put in stays in, if one of them couldn't be)
            DurableFiles.FlushDirectory(copy);
            DurableFiles.FlushDirectory(folder);
            history.AfterChange(user, changed, HistoryChangeKind.Change);
            _ = problemFinder.LookForProblems(folder);
        }
        return SolvingResult.Solved;
    }

    /// <summary>
    /// Deletes what is next to the archive of the folder (physical); where the folder is an encrypted one, it is overwritten first, as it may be
    /// what that was to protect.
    /// </summary>
    public Task<Solving> DeleteNextToArchiveAsync(string folder, string found, WorkProgress work)
        => WithGateAsync(folder, work, state =>
        {
            if (!IsStill(folder, state, FolderProblemKind.FilesNextToArchive, found))
                return SolvingResult.ChangedSince;
            bool shred = resolver.Resolve(folder) is { IsCertain: false } or { Settings.Encrypted: true }
                         || (ArchivedFolders.ArchiveFileOf(folder) is not null && folderPasswords.IsArchiveEncrypted(folder));
            archiver.DeleteForGood(archives.FolderOf(folder).WorkDirectory, [.. FolderProblemFinder.EntriesNextToArchive(folder).Select(name => Path.Combine(folder, name))],
                shred, work);
            return SolvingResult.Solved;
        });

    /// <summary>
    /// Unzips the archive that the folder (physical; not archived) holds into it, next to its other entries; a name that is taken gets a number.
    /// The archive is deleted last. Done as turning archiving off is, and finished after a crash the same way.
    /// </summary>
    /// <param name="password">Of the archive, if it has one; null to open it with the folder's, if that is known.</param>
    public Task<Solving> UnzipIntoPlaceAsync(string folder, string found, string? password, WorkProgress work)
        => WithGateAsync(folder, work, async state =>
        {
            ArchivedFolder archived = archives.FolderOf(folder);
            if (!IsStill(folder, state, FolderProblemKind.ArchiveNotTurnedOn, found) || Directory.Exists(archived.UnzippedDirectory))
                return SolvingResult.ChangedSince;
            if (!ArchiveReading.IsEncrypted(archived.ArchivePath, archived.Format))
                password = null;
            else
            {
                if (ArchiveReading.HasDamagedIndex(archived.ArchivePath, archived.Format))
                    return SolvingResult.ArchiveNotReadable;
                password ??= folderPasswords.EncryptionPasswordFolders(folder).Select(passwords.PasswordOf).FirstOrDefault(known => known is not null);
                if (password is null)
                    return SolvingResult.PasswordNeeded;
                if (!ArchiveReading.OpensWith(archived.ArchivePath, archived.Format, password))
                    return SolvingResult.PasswordDoesNotOpen;
            }

            EntryLocation location = locations.LocationOf(folder) ?? locations.Root;
            (string staging, string marker) = FolderContentsMover.MarkTurningOff(location, folder, archived, FolderContentsMover.NumberedMarkerExtension);
            try
            {
                _ = await archiver.UnzipAsync(archived with { UnzippedDirectory = staging }, password, work);
            }
            catch (Exception e)
            {
                File.Delete(marker);
                if (e is not ArchiveUnreadableException)
                    throw;
                logger.LogError(e, "The archive in {folder} can't be read", folder);
                return SolvingResult.ArchiveNotReadable;
            }
            if (!contentsMover.TryMoveInto(folder, staging, numbersTaken: true))
            {
                // (Everything is in staging again, and still in the archive, which is what stays)
                File.Delete(marker);
                DiskEntries.Delete(staging);
                return SolvingResult.InUse;
            }
            contentsMover.FinishTurningOff(location, folder, staging, marker);
            state.CouldNotBeTurnedOff = false;
            return SolvingResult.Solved;
        });

    /// <summary>Deletes the archive that the folder (physical; not archived) holds besides its other entries.</summary>
    public Task<Solving> DeleteArchiveAsync(string folder, string found, WorkProgress work)
        => WithGateAsync(folder, work, state =>
        {
            if (!IsStill(folder, state, FolderProblemKind.ArchiveNotTurnedOn, found))
                return SolvingResult.ChangedSince;
            archiver.DeleteForGood(archives.FolderOf(folder).WorkDirectory, [.. ArchivedFolder.ArchivePathsIn(folder).Where(File.Exists)], shred: false, work);
            state.CouldNotBeTurnedOff = false;
            return SolvingResult.Solved;
        });

    /// <summary>The archive that was put into the folder (physical) while it was unzipped is replaced the next time it is zipped.</summary>
    public Task<Solving> KeepCopyAsync(string folder, string found)
        => WithGateAsync(folder, work: null, state =>
        {
            if (!IsStill(folder, state, FolderProblemKind.ArchiveChanged, found) || archives.MountedAt(folder) is not { } mounted)
                return SolvingResult.ChangedSince;
            KnownArchives.Record(mounted.PhysicalPath, KnownArchives.In(folder));
            return SolvingResult.Solved;
        });

    /// <summary>
    /// The archive that was put into the folder (physical) while it was unzipped is what counts: its unzipped copy is deleted (overwritten first
    /// if it is an encrypted one), with the archive that the copy was unzipped from, if that is there too (of the other format).
    /// </summary>
    public Task<Solving> KeepArchiveAsync(string folder, string found, WorkProgress work)
        => WithGateAsync(folder, work, async state =>
        {
            if (!IsStill(folder, state, FolderProblemKind.ArchiveChanged, found) || archives.MountedAt(folder) is not { } mounted)
                return SolvingResult.ChangedSince;
            List<string> kept = [.. UnzippedCopies.UnknownArchives(folder, mounted.PhysicalPath).Select(archive => Path.Combine(folder, archive.Name))];
            if (!kept.All(archive => folderPasswords.CanBeOpened(folder, archive)))
                return SolvingResult.ArchiveNotReadable;

            // Nothing may use the copy, nor one unzipped in it (they go with it), and none of those may be zipped meanwhile
            List<FolderState> inside = [];
            try
            {
                DateTime giveUp = DateTime.UtcNow + FolderStates.MaxWaitForUses;
                foreach (EntryLocation inner in archives.UnzippedInside(mounted))
                {
                    FolderState innerState = states.StateOf(inner.MountPath!);
                    if (!await innerState.Gate.WaitAsync(FolderStates.MaxWaitForUses, work.Token))
                        return SolvingResult.InUse;
                    inside.Add(innerState);
                }
                work.BeginWaiting(WorkPhases.InUse);
                while (inside.Append(state).Any(used => Volatile.Read(ref used.Users) > 0))
                {
                    work.ThrowIfCancelled();
                    if (DateTime.UtcNow > giveUp)
                        return SolvingResult.InUse;
                    await Task.Delay(20);
                }
                work.EndWaiting();

                bool shred = resolver.Resolve(folder) is { IsCertain: false } or { Settings.Encrypted: true };
                List<string> replaced = [.. ArchivedFolder.ArchivePathsIn(folder).Where(File.Exists).Except(kept, StringComparer.OrdinalIgnoreCase)];
                copies.Unmount(mounted);
                try
                {
                    archiver.DeleteForGood(archives.FolderOf(folder).WorkDirectory, [mounted.PhysicalPath, .. replaced], shred, work);
                }
                catch when (Directory.Exists(mounted.PhysicalPath))
                {
                    // Not even begun (a file in it is open on the server, or it was cancelled): it is used as before
                    _ = copies.Mount(folder, mounted.PhysicalPath, state);
                    throw;
                }
                state.LastFailure = null;
                return SolvingResult.Solved;
            }
            finally
            {
                foreach (FolderState innerState in inside)
                    _ = innerState.Gate.Release();
                problemFinder.ForgetProblemsOfGone();
            }
        });

    /// <summary>An admin knows that the unzipped copy of the folder (physical) was gone.</summary>
    public Task<Solving> ConfirmLostCopyAsync(string folder)
        => WithGateAsync(folder, work: null, state =>
        {
            state.LostItsCopy = false;
            return SolvingResult.Solved;
        });

    /// <summary>The folder's (physical) archive is opened again the next time it is needed, though it couldn't be the last time.</summary>
    public Task<Solving> TryToOpenAgainAsync(string folder)
        => WithGateAsync(folder, work: null, state =>
        {
            state.Unopened = null;
            return SolvingResult.Solved;
        });

    /// <summary>
    /// Begins to unzip the folder (physical) with the password of its archive, which isn't the folder's: the next time it is zipped, the folder's
    /// is used. Not waited for, as it may take long.
    /// </summary>
    public async Task<Solving> OpenWithPasswordAsync(string folder, string found, string password)
    {
        Solving solving = await WithGateAsync(folder, work: null, state =>
        {
            if (!IsStill(folder, state, FolderProblemKind.WrongPassword, found))
                return SolvingResult.ChangedSince;
            if (!folderPasswords.ArchiveOpensWith(folder, password))
                return SolvingResult.PasswordDoesNotOpen;
            state.TypedPassword = password;
            return SolvingResult.Solved;
        });
        if (solving.Result == SolvingResult.Solved)
            _ = unzipper.Unzip(folder);
        return solving;
    }

    private Task<Solving> WithGateAsync(string folder, WorkProgress? work, Func<FolderState, SolvingResult> action)
        => WithGateAsync(folder, work, state => Task.FromResult<SolvingResult>(action(state)));

    /// <summary>Does it while the folder is neither zipped nor unzipped, then looks at it again.</summary>
    private async Task<Solving> WithGateAsync(string folder, WorkProgress? work, Func<FolderState, Task<SolvingResult>> action)
    {
        FolderState state = states.StateOf(folder);
        await FolderStates.EnterGateAsync(state, work);
        try
        {
            if (work is not null)
                Volatile.Write(ref state.HeldBy, work);
            // (Off the thread of the request: it reads and writes the disk without waiting in between)
            return await Task.Run(() => action(state));
        }
        finally
        {
            _ = problemFinder.Look(folder, state);
            FolderStates.LeaveGate(state);
        }
    }
}
