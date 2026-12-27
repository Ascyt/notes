using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.Transfer;

/// <summary>The points between the steps of a <see cref="TransferExecutor"/>.</summary>
public enum TransferStep
{
    /// <summary>Everything is copied, and nothing is in place yet.</summary>
    Copied,

    /// <summary>It is all in place, and what is left of it is deleted next.</summary>
    Placed
}

/// <summary>
/// The second stage of a transfer: does what the <see cref="TransferPlanner"/> found out, as a transaction. Specified in
/// docs/development/storage-operations.md ("On which disk").
/// <list type="number">
/// <item>Copy: everything is copied into a staging folder in the app's data of the target's location (the root or a bridge, so the same volume),
/// so a failure here only means deleting the staging folder. This is the one step that may cross from one volume to another. For a move, the
/// copies are written through to the disk and compared with the originals.</item>
/// <item>Commit: the copies are renamed into the target directory. Only then, for a move, are the originals renamed into a staging folder of
/// their own location, so there is always a complete copy of everything and a failure can be rolled back by renames. The staging folders are
/// deleted last (<see cref="TransferLeftovers"/>), which takes long for many files and is in nobody's way.</item>
/// </list>
/// What is moved within its location skips the copy: it is renamed into the target directory. A delete skips the copy and the commit: renaming
/// the originals into the staging folder makes them all disappear at once, and can still be undone.
/// Failures are thrown as <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>, after everything has been undone.
/// </summary>
public sealed class TransferExecutor(EntryLocations locations, TransferTexts texts, ILogger<TransferExecutor> logger)
{
    /// <summary>Called at each point between the steps (only the tests listen, to stop it there).</summary>
    public Action<TransferStep>? StepReached { get; set; }

    /// <summary>What is done with one item.</summary>
    /// <param name="Destination">Where it goes (unused by a delete).</param>
    /// <param name="Staged">Where its copy is made, in the location it goes to.</param>
    /// <param name="Trash">Where the original is put before it is deleted, in its own location.</param>
    /// <param name="IsRenamed">Whether it is moved by renaming it, without a copy.</param>
    private sealed record Step(TransferItem Item, string Destination, string Staged, string Trash, bool IsRenamed);

    /// <summary>A copied file, with what the original was like when it was copied.</summary>
    private sealed record CopiedFile(string Original, string Copy, string Name, long Length, DateTime LastWrite);

    /// <param name="work">
    /// Told how far it got, by its steps (<see cref="WorkSteps"/>). Stops it while it copies, also in the middle of a file (what was copied into
    /// the staging folder is deleted, nothing else has changed), and before anything else begins. The renames that follow are not stopped: they
    /// are quick, and stopping among them would leave things half moved.
    /// </param>
    /// <param name="beforeCommit">
    /// Called once everything is copied, right before the first entry is put in place or taken away (again if that has to be done in another
    /// way): takes what is locked only from then on.
    /// </param>
    /// <returns>What is left to be deleted, by the caller. After a failure nothing is.</returns>
    public TransferLeftovers Execute(TransferKind kind, string physicalTarget, List<TransferItem> items, WorkProgress work,
        Action? beforeCommit = null)
    {
        // One staging folder in each location the transfer touches: renames only work within a volume
        string id = Guid.NewGuid().ToString("N");
        string StagingFor(string physicalPath) => Path.Combine(locations.TempDirectoryFor(physicalPath, "transfer"), id);
        List<Step> steps = [.. items.Select((item, i) => new Step(item,
            Destination: Path.Combine(physicalTarget, item.Name),
            Staged: Path.Combine(StagingFor(physicalTarget), "copies", i.ToString()),
            Trash: Path.Combine(StagingFor(item.Source), "originals", i.ToString()),
            IsRenamed: kind == TransferKind.Move && GoesByRename(item, physicalTarget)))];
        string[] stagings = [.. items.Select(item => StagingFor(item.Source)).Append(StagingFor(physicalTarget))
            .Distinct(StringComparer.OrdinalIgnoreCase)];

        try
        {
            if (kind == TransferKind.Delete)
            {
                beforeCommit?.Invoke();
                work.Finish();
                work.Begin(WorkPhases.DeletingEntries);
                TrashOriginals(steps, kind);
            }
            else
                CopyAndCommit(kind, physicalTarget, steps, work, beforeCommit);
        }
        // (Those that KeepsStaging says are to be kept are for whoever has to sort it out)
        catch (Exception e) when (e is not TransferException { KeepsStaging: true })
        {
            // The staging copies
            DeleteStagings(stagings, WorkPhases.DeletingOriginals, work: null);
            throw;
        }
        // The originals after a move or delete, or empty folders
        return new TransferLeftovers(() =>
        {
            StepReached?.Invoke(TransferStep.Placed);
            DeleteStagings(stagings, kind == TransferKind.Delete ? WorkPhases.DeletingEntries : WorkPhases.DeletingOriginals, work);
        });
    }

    /// <summary>Whether a move of the entry into the directory only renames it, all of it.</summary>
    public bool GoesByRename(TransferItem item, string physicalTarget)
        => locations.LocationOf(item.Source) == locations.LocationOf(physicalTarget) && CanGoWhole(item);

    /// <summary>
    /// Whether the entry can be moved as it is, by renaming it. Not if something in it stays where it is, or if a configuration in it isn't
    /// among what is taken (the user may not manage them, so the permissions it sets don't go along). Anything else the planner didn't see
    /// (a file that just came in from outside the app) goes along.
    /// </summary>
    private static bool CanGoWhole(TransferItem item)
    {
        if (!item.IsDirectory)
            return true;
        if (item.StaysBehind.Count > 0)
            return false;
        HashSet<string> taken = [.. item.Contents.Select(entry => entry.RelativePath)];
        return !Directory.EnumerateFiles(item.Source, "*", DiskEntries.AllWithoutLinks)
            .Any(file => OwnFile.IsSettingsFile(Path.GetFileName(file)) && !taken.Contains(Path.GetRelativePath(item.Source, file)));
    }

    private void CopyAndCommit(TransferKind kind, string physicalTarget, List<Step> steps, WorkProgress work, Action? beforeCommit)
    {
        List<Step> copied = [.. steps.Where(step => !step.IsRenamed)];
        if (copied.Count > 0)
        {
            CopyAll(kind, copied, work);
            StepReached?.Invoke(TransferStep.Copied);
        }

        // Put everything in place...
        beforeCommit?.Invoke();
        work.Finish();
        work.Begin(copied.Count > 0 ? WorkPhases.PlacingEntries : WorkPhases.MovingEntries, steps.Count);
        List<Step> placed = [];
        try
        {
            foreach (Step step in steps)
            {
                if (step.IsRenamed)
                    RenameWithinVolume(step.Item.Source, step.Destination);
                else
                    MoveEntry(step.Staged, step.Destination, step.Item.IsDirectory);
                placed.Add(step);
                work.Add(files: 1);
            }

            // ...and, for a move, take the originals of the copies away, once it is sure that the copies stay where they are now
            if (kind == TransferKind.Move && copied.Count > 0)
            {
                foreach (Step step in copied.Where(step => !step.Item.IsDirectory))
                    DurableFiles.FlushFile(step.Destination);
                DurableFiles.FlushDirectory(physicalTarget);
                TrashOriginals(copied, kind);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // (The originals of the copies are back where they were by now: TrashOriginals puts them back itself)
            TakeBack(placed);

            // Something else is mounted inside the location, so renaming isn't possible there: what would have been renamed is copied as well
            if (e is IOException acrossVolumes && IsAcrossVolumes(acrossVolumes) && copied.Count < steps.Count)
            {
                foreach (Step step in copied)
                    DeleteEntry(step.Staged);
                work.CanBeCancelledAgain();
                CopyAndCommit(kind, physicalTarget, [.. steps.Select(step => step with { IsRenamed = false })], work, beforeCommit);
                return;
            }

            if (e is IOException && placed.Count < steps.Count && Path.Exists(steps[placed.Count].Destination))
                throw new TransferException(StatusCodes.Status409Conflict,
                    texts.CreatedInTheMeantime(steps[placed.Count].Item.Name));
            throw;
        }

        // The move is done; what wasn't copied goes back where it was
        if (kind == TransferKind.Move)
            foreach (Step step in copied.Where(step => step.Item.IsDirectory))
                PutBackWhatStaysBehind(step);
    }

    /// <summary>Undoes what was put in place: copies are deleted, and what was renamed is renamed back.</summary>
    private void TakeBack(List<Step> placed)
    {
        bool isComplete = true;
        foreach (Step step in Enumerable.Reverse(placed))
        {
            if (!step.IsRenamed)
            {
                DeleteEntry(step.Destination);
                continue;
            }

            try
            {
                RenameWithinVolume(step.Destination, step.Item.Source);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Extremely unlikely (a rename just worked the other way round). It is whole where it is now.
                logger.LogCritical(e, "Could not put {source} back from {destination}", step.Item.Source, step.Destination);
                isComplete = false;
            }
        }

        if (!isComplete)
            throw new TransferException(StatusCodes.Status500InternalServerError, texts.MoveNotPutBack);
    }

    /// <summary>
    /// After a move of a directory, puts what is left in its original in the trash, as it wasn't copied, back where it was: what the user
    /// doesn't know of (<see cref="TransferItem.StaysBehind"/>), and what the planner didn't see (a file that came in from outside the app
    /// meanwhile, or lay next to an archive), which would otherwise be deleted with the original. The directories it was in are made
    /// again, each with its own files (the settings, which hold what it says about the entries in it, being listed among that). If that
    /// fails, the trash is kept, so that nothing is lost.
    /// </summary>
    private void PutBackWhatStaysBehind(Step step)
    {
        try
        {
            foreach (string left in NotCopied(step.Item, step.Trash))
            {
                if (!step.Item.StaysBehind.Contains(left))
                    logger.LogWarning("{entry} in {source} wasn't moved along, as it wasn't there when the move was checked, or is none of the entries: "
                        + "it stays where it is", left, step.Item.Source);

                // The directories on the way, outermost first (the moved directory itself among them), with their own files
                string[] names = left.Split(Path.DirectorySeparatorChar);
                for (int depth = 0; depth < names.Length; depth++)
                {
                    string relative = Path.Combine(names[..depth]);
                    string directory = Path.Combine(step.Item.Source, relative);
                    _ = Directory.CreateDirectory(directory);
                    // (The permissions first, so that the directory is never there without them once it has its configuration)
                    foreach (string ownFile in OwnFile.Names)
                    {
                        string trashed = Path.Combine(step.Trash, relative, ownFile);
                        string putBack = Path.Combine(directory, ownFile);
                        if (File.Exists(trashed) && !File.Exists(putBack))
                            File.Move(trashed, putBack);
                    }
                }

                string from = Path.Combine(step.Trash, left);
                // (The definition of a list that came in meanwhile was put back with its directory)
                if (Path.Exists(from))
                    MoveEntry(from, Path.Combine(step.Item.Source, left), Directory.Exists(from));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogCritical(e, "Could not put what was left in {trash} back into {source} after a move", step.Trash, step.Item.Source);
            throw new TransferException(StatusCodes.Status500InternalServerError, texts.MoveNotTidiedUp, keepsStaging: true);
        }
    }

    /// <summary>
    /// What is in the original (<paramref name="directory"/>: where it is now) but wasn't copied, by relative path, the outermost of each.
    /// Without the configurations: one that wasn't copied is one the user may not manage, which goes away with its directory.
    /// </summary>
    private static List<string> NotCopied(TransferItem item, string directory)
    {
        HashSet<string> copied = new(item.Contents.Select(entry => entry.RelativePath),
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        List<string> left = [];
        void LookIn(string relative)
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(Path.Combine(directory, relative)).EnumerateFileSystemInfos("*", DirectEntries))
            {
                string path = Path.Combine(relative, entry.Name);
                if (!copied.Contains(path))
                {
                    if (entry is DirectoryInfo || !OwnFile.IsSettingsFile(entry.Name))
                        left.Add(path);
                }
                else if (entry is DirectoryInfo)
                    LookIn(path);
            }
        }

        LookIn("");
        return left;
    }

    /// <summary>
    /// Renames the originals into the trash folders (each in its own location). If one can't be (e.g. it is open elsewhere), the ones already
    /// renamed are put back and the exception is rethrown.
    /// </summary>
    private void TrashOriginals(List<Step> steps, TransferKind kind)
    {
        List<Step> trashed = [];
        try
        {
            foreach (Step step in steps)
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(step.Trash)!);
                MoveEntry(step.Item.Source, step.Trash, step.Item.IsDirectory);
                trashed.Add(step);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (Step step in trashed)
            {
                try
                {
                    MoveEntry(step.Trash, step.Item.Source, step.Item.IsDirectory);
                }
                catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
                {
                    // Extremely unlikely (a rename just worked the other way round). For a move the copies stay in place, so nothing is lost
                    // either way, and the staging folder is kept for whoever has to sort it out.
                    logger.LogCritical(restoreError, "Could not put {source} back from {trash}", step.Item.Source, step.Trash);
                    throw new TransferException(StatusCodes.Status500InternalServerError,
                        kind == TransferKind.Delete
                            ? texts.DeleteNotUndone
                            : texts.MoveNotUndone,
                        keepsStaging: true);
                }
            }

            throw;
        }
    }

    /// <param name="work">For what was done: told how much of the originals is deleted (<paramref name="step"/>), if there are any.</param>
    private void DeleteStagings(string[] stagings, string step, WorkProgress? work)
    {
        int originals = work is null ? 0 : CountOriginals(stagings);
        if (originals > 0)
            work!.Begin(step, originals);
        foreach (string staging in stagings)
            try
            {
                DiskEntries.Delete(staging, work);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Could not delete the temporary folder {staging} of a transfer", staging);
            }
    }

    /// <summary>How many files of the originals are to be deleted (only for telling how far it got).</summary>
    private static int CountOriginals(string[] stagings)
    {
        try
        {
            return stagings.Sum(DiskEntries.CountFiles);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Copies the items into the staging folder. For a move, every copy is then on the disk (not only in the system's cache) and complete:
    /// the originals are deleted in reliance on it.
    /// </summary>
    private void CopyAll(TransferKind kind, List<Step> steps, WorkProgress work)
    {
        work.Begin(WorkPhases.CopyingEntries);
        List<string> toCopy = [.. steps.SelectMany(step => step.Item.IsDirectory
            ? step.Item.Contents.Where(entry => !entry.IsDirectory).Select(entry => entry.Path)
            : [step.Item.Source])];
        work.SetTotal(toCopy.Count, toCopy.Sum(file => new FileInfo(file).Length));

        List<CopiedFile> files = [];
        foreach (Step step in steps)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(step.Staged)!);
            CopyEntry(step, writeThrough: kind == TransferKind.Move, files, work);
            if (kind == TransferKind.Copy)
                TakeKeywordsOut(step);
            if (kind == TransferKind.Move && step.Item.IsDirectory)
                DurableFiles.FlushDirectories(step.Staged);
        }

        if (kind == TransferKind.Move)
            foreach (CopiedFile file in files)
                CheckCopy(file);
    }

    /// <summary>
    /// Copies the entry, and of a directory exactly the contents the planner checked (nothing hidden from the user, nothing that came later).
    /// </summary>
    /// <param name="writeThrough">Whether each file is written through to the disk.</param>
    /// <param name="files">Gets the files that were copied.</param>
    private static void CopyEntry(Step step, bool writeThrough, List<CopiedFile> files, WorkProgress work)
    {
        TransferItem item = step.Item;
        void CopyFile(string source, string destination, string name)
        {
            FileInfo original = new(source);
            files.Add(new CopiedFile(source, destination, name, original.Length, original.LastWriteTimeUtc));
            DiskEntries.CopyFile(source, destination, work);
            if (writeThrough)
                DurableFiles.FlushFile(destination);
        }

        if (!item.IsDirectory)
        {
            CopyFile(item.Source, step.Staged, item.Name);
            return;
        }

        _ = Directory.CreateDirectory(step.Staged);
        foreach (InsideEntry entry in item.Contents)
        {
            string entryDestination = Path.Combine(step.Staged, entry.RelativePath);
            if (entry.IsDirectory)
                _ = Directory.CreateDirectory(entryDestination);
            else
                CopyFile(entry.Path, entryDestination, Path.Combine(item.Name, entry.RelativePath).Replace('\\', '/'));
        }
    }

    /// <summary>
    /// A copy has no keywords, as they would be there twice (docs/administration/keywords.md). Taken out while it is staged, so that they never
    /// are. The rest of what is set about them stays.
    /// </summary>
    private static void TakeKeywordsOut(Step step)
    {
        foreach (InsideEntry entry in step.Item.Contents.Where(entry => !entry.IsDirectory
                     && OwnFile.Keywords.Is(Path.GetFileName(entry.RelativePath))))
        {
            string copy = Path.Combine(step.Staged, entry.RelativePath);
            string text = File.ReadAllText(copy);
            string without = Configuration.ConfigText.WithoutKeywords(text);
            if (without != text)
                File.WriteAllText(copy, without);
        }
    }

    /// <summary>
    /// Fails if the copy isn't complete, or if the original was changed since (from outside the app, which holds its lock): the change would
    /// be deleted with it.
    /// </summary>
    private void CheckCopy(CopiedFile file)
    {
        FileInfo original = new(file.Original);
        if (!original.Exists || original.Length != file.Length || original.LastWriteTimeUtc != file.LastWrite)
            throw new TransferException(StatusCodes.Status409Conflict, texts.ChangedInTheMeantime(file.Name));
        long copiedLength = new FileInfo(file.Copy).Length;
        if (copiedLength != file.Length)
            throw new IOException($"The copy of {file.Original} has {copiedLength} bytes instead of {file.Length}.");
    }

    private static void MoveEntry(string source, string destination, bool isDirectory)
    {
        if (isDirectory)
            Directory.Move(source, destination);
        else
            File.Move(source, destination);
    }

    /// <summary>
    /// Renames the entry, or fails (<see cref="IsAcrossVolumes"/>) where that isn't possible. <see cref="Directory.Move"/> also for a file:
    /// <see cref="File.Move(string, string)"/> would copy it then, without writing it through, and delete the original.
    /// </summary>
    private static void RenameWithinVolume(string source, string destination)
        => Directory.Move(source, destination);

    /// <summary>Whether a rename failed as the two paths aren't on the same volume.</summary>
    private static bool IsAcrossVolumes(IOException e)
        => e.HResult == (OperatingSystem.IsWindows() ? unchecked((int)0x80070011) : CrossDeviceLink);

    private const int CrossDeviceLink = 18;


    private static readonly EnumerationOptions DirectEntries = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    private void DeleteEntry(string physical)
    {
        try
        {
            DiskEntries.Delete(physical);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not remove {path} while undoing a transfer", physical);
        }
    }
}
