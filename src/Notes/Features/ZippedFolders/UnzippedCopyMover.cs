using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>An entry that is renamed, moved within its location, or deleted.</summary>
/// <param name="From">Where it is (physical; for an archived folder the folder itself, <see cref="ArchivedFolders.OuterOf"/>).</param>
/// <param name="To">Where it goes, in the same location; null if it is deleted.</param>
public sealed record EntryMove(string From, string? To);

/// <summary>
/// Takes the unzipped copies of the archived folders at or in an entry along when it is renamed, moved within its location or deleted, instead of
/// zipping them first (docs/development/storage-operations.md, What is unzipped goes along). All of them are in one directory
/// (<see cref="ArchiveSettingsResolver.UnzippedDirectoryOf"/>), so that is one rename. A marker (<see cref="CopyMoveMarker"/>) says what is being
/// done, and the start finishes it after a crash (<see cref="Recover"/>). The rule in both: the copies are where the entry is.
/// </summary>
public sealed class UnzippedCopyMover(EntryLocations locations, FolderStates states, ArchivedFolders archives, ArchiveSettingsResolver resolver,
    UnzippedCopies copies, ArchivePasswords passwords, FolderPasswords folderPasswords, PasswordLocks passwordLocks, FolderArchiver archiver,
    LeftoverDeletion leftovers, ILogger<UnzippedCopyMover> logger)
{
    /// <summary>Called when the copies were taken along, and when the entry is where it goes: for the tests, which look at the disk then.</summary>
    public Action<string>? StepReached { get; set; }

    /// <summary>The copies of one entry, on their way.</summary>
    private sealed record CarriedCopies(EntryMove Move, string From, string To, CopyMoveMarker Marker, bool WereEncrypted)
    {
        public bool WereMoved { get; set; }
    }

    /// <summary>Whether something at or in the entry (<see cref="EntryMove.From"/>) is unzipped.</summary>
    public bool HoldsUnzipped(string entry) => MountedOf(entry).Count > 0;

    /// <summary>The copies that are mounted at or in the entry, the outermost first.</summary>
    private List<EntryLocation> MountedOf(string entry)
    {
        string copiesOfEntry = resolver.UnzippedDirectoryOf(entry);
        return [.. locations.UnzippedArchives.Where(archive => IsSameOrInside(archive.PhysicalPath, copiesOfEntry))
            .OrderBy(archive => archive.PhysicalPath.Length)];
    }

    /// <summary>
    /// Moves or deletes the entries with <paramref name="action"/>, and takes the unzipped copies at or in them along. Nothing in them is used,
    /// zipped or unzipped meanwhile. If an entry stayed where it was, so do its copies.
    /// </summary>
    /// <param name="action">
    /// Given the archived folders at or in the entries (physical), which are neither mounted then nor have their copies where they were.
    /// </param>
    /// <param name="isDone">Whether the action did it: only then are the copies of a deleted entry deleted.</param>
    /// <param name="checkedContents">What was read of those that are zipped: it holds their gates.</param>
    /// <exception cref="IOException">If something in them is in use, or an archive was changed: nothing was done then.</exception>
    /// <exception cref="OperationCanceledException">If <paramref name="work"/> was cancelled while this waited: nothing was done then.</exception>
    public async Task<T> WhileCarriedAsync<T>(IReadOnlyList<EntryMove> moves, Func<IReadOnlyList<string>, Task<T>> action, Func<T, bool> isDone,
        WorkProgress work, ZippedContents? checkedContents = null)
    {
        List<string> entries = [.. moves.Select(move => move.From)];
        for (;;)
        {
            List<string> archived = archives.ArchivedAtOrBelow(entries);
            List<EntryLocation> mounted = [.. entries.SelectMany(MountedOf)];
            List<FolderState> gates = [];
            try
            {
                // (Also those of where they go, so that nobody unzips an old archive there before its copy is in place. All in one order, so that
                // two of these never wait for each other.)
                foreach (FolderState state in archived.Concat(mounted.Select(copy => copy.MountPath!)).Concat(NewPlacesOf(moves, mounted))
                             .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).Select(states.StateOf)
                             .Where(state => checkedContents?.Holds(state) != true))
                {
                    // (What only saves space needn't be waited for)
                    Volatile.Read(ref state.Zipping)?.StopBecauseOpened();
                    await FolderStates.EnterGateAsync(state, work);
                    Volatile.Write(ref state.HeldBy, work);
                    gates.Add(state);
                }
                // Zipped or unzipped before their gates were taken: looked at again
                if (!mounted.SequenceEqual(entries.SelectMany(MountedOf)))
                    continue;

                await WaitUntilUnusedAsync(mounted, work);
                if (mounted.Any(copy => UnzippedCopies.UnknownArchives(copy.MountPath!, copy.PhysicalPath).Count > 0))
                    throw new IOException("The archive of a folder was changed while it was unzipped.");
                work.ThrowIfCancelled();
                return await CarryAsync(moves, mounted, archived, action, isDone, work);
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

    /// <summary>Where the folders of the copies are once their entries were moved.</summary>
    private IEnumerable<string> NewPlacesOf(IReadOnlyList<EntryMove> moves, List<EntryLocation> mounted)
        => from move in moves
           let to = move.To
           where to is not null
           let copiesFrom = resolver.UnzippedDirectoryOf(move.From)
           let copiesTo = resolver.UnzippedDirectoryOf(to)
           from copy in mounted
           where IsSameOrInside(copy.PhysicalPath, copiesFrom)
           select FolderAfter(copy, move.From, to, copiesFrom, copiesTo);

    /// <summary>The path of the folder that the copy is of, after the entry and its copies were moved (one in another copy goes with that).</summary>
    private static string FolderAfter(EntryLocation copy, string from, string to, string copiesFrom, string copiesTo)
        => IsSameOrInside(copy.MountPath!, copiesFrom) ? Moved(copy.MountPath!, copiesFrom, copiesTo) : Moved(copy.MountPath!, from, to);

    private static string Moved(string path, string from, string to)
        => Normalize(Path.Combine(to, Path.GetRelativePath(from, path)));

    private async Task WaitUntilUnusedAsync(List<EntryLocation> mounted, WorkProgress work)
    {
        List<FolderState> used = [.. mounted.Select(copy => states.StateOf(copy.MountPath!))];
        bool AreUsed() => used.Any(state => Volatile.Read(ref state.Users) > 0);
        if (!AreUsed())
            return;
        // (Not forever: a request that uses it may be the one that wants it moved)
        DateTime giveUp = DateTime.UtcNow + FolderStates.MaxWaitForUses;
        work.BeginWaiting(WorkPhases.InUse);
        while (AreUsed())
        {
            work.ThrowIfCancelled();
            if (DateTime.UtcNow > giveUp)
                throw new IOException("Something in it is in use.");
            await Task.Delay(20);
        }
        work.EndWaiting();
    }

    private async Task<T> CarryAsync<T>(IReadOnlyList<EntryMove> moves, List<EntryLocation> mounted, List<string> archived,
        Func<IReadOnlyList<string>, Task<T>> action, Func<T, bool> isDone, WorkProgress work)
    {
        if (mounted.Count == 0)
            return await action(archived);

        List<FolderState> moving = [.. mounted.Select(copy => copy.MountPath!).Concat(NewPlacesOf(moves, mounted)).Select(states.StateOf).Distinct()];
        List<CarriedCopies> carried = [];
        List<EntryLocation> unmounted = [];
        List<(string Path, bool WasEncrypted)> toDelete = [];
        bool succeeded = false;
        T result;
        try
        {
            foreach (EntryMove move in moves)
            {
                List<EntryLocation> ofEntry = MountedOf(move.From);
                if (ofEntry.Count == 0)
                    continue;
                CopyMoveMarker marker = CopyMoveMarker.Write(locations.LocationOf(move.From) ?? locations.Root, move);
                carried.Add(new CarriedCopies(move, resolver.UnzippedDirectoryOf(move.From),
                    move.To is null ? marker.StagingPath : resolver.UnzippedDirectoryOf(move.To), marker,
                    ofEntry.Any(copy => archives.IsEncrypted(copy.MountPath!))));
            }
            foreach (FolderState state in moving)
                Volatile.Write(ref state.IsMoving, true);

            foreach (EntryLocation copy in mounted)
            {
                // (Those inside one go with it. What is deleted needs no last commit.)
                if (archives.MountedAt(copy.MountPath!) is not null)
                    copies.Unmount(copy, commitsHistory: carried.Any(of => of.Move.To is not null && IsSameOrInside(copy.PhysicalPath, of.From)));
                unmounted.Add(copy);
            }
            foreach (CarriedCopies of in carried)
            {
                CopyMoveMarker.Rename(of.From, of.To);
                of.WereMoved = true;
            }
            StepReached?.Invoke("copies");

            result = await action(archived);
            succeeded = isDone(result);
            StepReached?.Invoke("entries");
        }
        finally
        {
            foreach (CarriedCopies of in carried)
                if (Settle(of, unmounted, succeeded) is { } left)
                    toDelete.Add((left, of.WereEncrypted));
            foreach (FolderState state in moving)
                Volatile.Write(ref state.IsMoving, false);
        }

        // (Overwriting takes long: behind the answer. Whatever isn't deleted is found at the next start.)
        leftovers.DeleteInBackground([.. toDelete.Where(left => left.WasEncrypted).Select(left => left.Path)]);
        foreach ((string path, _) in toDelete.Where(left => !left.WasEncrypted))
            archiver.DeleteTakenAway(path, work);
        return result;
    }

    /// <summary>
    /// Puts the copies to where their entry is now, and mounts them there; those of an entry that was deleted are taken away.
    /// </summary>
    /// <returns>What is left to delete.</returns>
    private string? Settle(CarriedCopies carried, List<EntryLocation> unmounted, bool succeeded)
    {
        EntryMove move = carried.Move;
        try
        {
            string isAt = carried.WereMoved ? carried.To : carried.From;
            if (move.To is null && succeeded && !Directory.Exists(move.From))
            {
                passwords.ForgetTree(move.From);
                passwords.ForgetTree(carried.From);
                string left = archiver.TakeAway(carried.Marker.WorkDirectory, isAt);
                carried.Marker.Delete();
                return left;
            }

            bool arrived = move.To is not null && IsThere(move.To);
            string entry = arrived ? move.To! : move.From;
            if (!Directory.Exists(entry))
            {
                logger.LogCritical("{entry} is neither where it was nor where it was to go. What was unzipped of it is kept in {copies}", move.From, isAt);
                carried.Marker.Delete();
                return null;
            }

            string goesTo = arrived ? carried.To : carried.From;
            if (!string.Equals(isAt, goesTo, StringComparison.Ordinal))
                CopyMoveMarker.Rename(isAt, goesTo, tries: 10);
            carried.Marker.Delete();
            foreach (EntryLocation copy in unmounted.Where(copy => IsSameOrInside(copy.PhysicalPath, carried.From)))
                MountAgain(FolderAfter(copy, move.From, entry, carried.From, goesTo), Moved(copy.PhysicalPath, carried.From, goesTo));
            if (arrived)
                TakePasswordsAlong(carried, move.To!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // (The marker is still there, if the copies aren't where they belong)
            logger.LogCritical(e, "The unzipped copies of {entry} could not be put back into place; the next start does it", move.From);
        }
        return null;
    }

    private void MountAgain(string folder, string copy)
    {
        // (An entry that had to be copied has an archive with another time: it was checked right before that it is the copy's own)
        if (UnzippedCopies.UnknownArchives(folder, copy).Count > 0)
            KnownArchives.Record(copy, KnownArchives.In(folder));
        _ = copies.Mount(folder, copy, states.StateOf(folder));
    }

    private void TakePasswordsAlong(CarriedCopies carried, string entry)
    {
        // (What encrypts them again, and what the browser unlocked in them: both are known by the physical path)
        List<string> known = [.. passwords.TreeMoved(carried.Move.From, entry), .. passwords.TreeMoved(carried.From, carried.To)];
        foreach (string passwordFolder in known)
            folderPasswords.ForgetPasswordIfUnneeded(passwordFolder);
        passwordLocks.TreeMoved(carried.From, carried.To);
    }

    /// <summary>Whether the directory is there by exactly this name (a rename may only change its case).</summary>
    private static bool IsThere(string path)
        => Directory.Exists(path) && Directory.EnumerateDirectories(Path.GetDirectoryName(path)!)
            .Any(other => string.Equals(Path.GetFileName(other), Path.GetFileName(path), StringComparison.Ordinal));

    /// <summary>
    /// Finishes what the app was doing when it stopped (the markers of the location): the copies go to where their entry is, and are deleted
    /// with the leftovers if it was deleted. Before the copies are looked for.
    /// </summary>
    internal void Recover(EntryLocation location)
    {
        foreach (CopyMoveMarker marker in CopyMoveMarker.In(location, logger))
        {
            try
            {
                (string from, string? to) = (marker.Move.From, marker.Move.To);
                string copiesFrom = resolver.UnzippedDirectoryOf(from);
                string copiesTo = to is null ? marker.StagingPath : resolver.UnzippedDirectoryOf(to);
                bool wasThere = Directory.Exists(from) && (to is null || !IsSame(from, to) || !IsThere(to));
                if (!wasThere && to is null)
                {
                    foreach (string left in new[] { copiesTo, copiesFrom }.Where(Directory.Exists))
                        _ = archiver.TakeAway(marker.WorkDirectory, left);
                    marker.Delete();
                    continue;
                }
                if (!wasThere && !Directory.Exists(to))
                {
                    logger.LogError("{from} was being moved to {to} when the app stopped, and is in neither place: its unzipped copies stay as they are",
                        from, to);
                    continue;
                }

                (string isAt, string goesTo) = wasThere ? (copiesTo, copiesFrom) : (copiesFrom, copiesTo);
                // (Also if only the case differs, which are two places on Linux)
                if (Directory.Exists(isAt) && !string.Equals(isAt, goesTo, StringComparison.Ordinal))
                {
                    logger.LogWarning("{from} was being moved when the app stopped: its unzipped copies are put to where it is, {copies}", from, goesTo);
                    CopyMoveMarker.Rename(isAt, goesTo);
                }
                marker.Delete();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "Could not put the unzipped copies of {from} into place; it is tried again at the next start", marker.Move.From);
            }
        }
    }
}
