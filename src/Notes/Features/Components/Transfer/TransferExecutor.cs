using Notes.Features.Bridges;
using Notes.Features.Helpers;

namespace Notes.Features.Components.Transfer;

/// <summary>
/// The second stage of a transfer: does what the <see cref="TransferPlanner"/> found out, as a transaction.
/// <list type="number">
/// <item>Copy: everything is copied into a staging folder in the app's data of the target's location (the root or a bridge, so the same volume),
/// so a failure here only means deleting the staging folder. This is the one step that may cross from one volume to another.</item>
/// <item>Commit: the copies are renamed into the target directory. Only then, for a move, are the originals renamed into a staging folder of
/// their own location, so there is always a complete copy of everything and a failure can be rolled back by renames. The staging folders are
/// deleted last.</item>
/// </list>
/// A delete skips the copy and the commit: renaming the originals into the staging folder makes them all disappear at once, and can still be undone.
/// Failures are thrown as <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>, after everything has been undone.
/// </summary>
public sealed class TransferExecutor(EntryLocations locations, TransferTexts texts, ILogger<TransferExecutor> logger)
{
    /// <param name="reportProgress">Told how much is done (0 to 1) as it goes.</param>
    /// <param name="cancellationToken">
    /// Stops it while it copies (after any file; what was copied into the staging folder is deleted, nothing else has changed) and before a
    /// delete begins. The renames that follow are not stopped: they are quick, and stopping among them would leave things half moved.
    /// </param>
    public void Execute(TransferKind kind, string physicalTarget, List<TransferItem> items, Action<double> reportProgress,
        CancellationToken cancellationToken = default)
    {
        // One staging folder in each location the transfer touches: renames only work within a volume
        string id = Guid.NewGuid().ToString("N");
        string StagingFor(string physicalPath) => Path.Combine(locations.TempDirectoryFor(physicalPath, "transfer"), id);
        string stagedCopies = Path.Combine(StagingFor(physicalTarget), "copies");
        string[] trashOf = [.. items.Select((item, i) => Path.Combine(StagingFor(item.Source), "originals", i.ToString()))];
        string[] stagings = [.. items.Select(item => StagingFor(item.Source)).Append(StagingFor(physicalTarget))
            .Distinct(StringComparer.OrdinalIgnoreCase)];
        bool keepStaging = false;

        try
        {
            if (kind != TransferKind.Delete)
                _ = Directory.CreateDirectory(stagedCopies);
            foreach (string trash in trashOf)
                _ = Directory.CreateDirectory(Path.GetDirectoryName(trash)!);

            cancellationToken.ThrowIfCancellationRequested();
            if (kind == TransferKind.Delete)
                TrashOriginals(items, trashOf, kind, reportProgress);
            else
                CopyAndCommit(kind, physicalTarget, items, stagedCopies, trashOf, reportProgress, cancellationToken);
        }
        catch (TransferException e) when (e.KeepsStaging)
        {
            keepStaging = true;
            throw;
        }
        finally
        {
            // What is left is the staging copies after a failure, or the originals after a move or delete. Failing to remove them doesn't fail
            // the transfer.
            if (!keepStaging)
                foreach (string staging in stagings)
                    DeleteStaging(staging);
        }
    }

    private void CopyAndCommit(TransferKind kind, string physicalTarget, List<TransferItem> items, string stagedCopies, string[] trashOf,
        Action<double> reportProgress, CancellationToken cancellationToken)
    {
        // Copying is what takes time (the rest is renames), so the progress is how much of it is done
        long totalWork = items.Sum(item => item.IsDirectory
            ? WorkOf(item.Source, isDirectory: true) + item.Contents.Sum(entry => WorkOf(entry.Path, entry.IsDirectory))
            : WorkOf(item.Source, isDirectory: false));
        long doneWork = 0;
        void Copied(long work)
        {
            doneWork += work;
            reportProgress((double)doneWork / totalWork);
            // (Only the staging copies are there yet: stopping here changes nothing)
            cancellationToken.ThrowIfCancellationRequested();
        }

        for (int i = 0; i < items.Count; i++)
            CopyEntry(items[i], Path.Combine(stagedCopies, i.ToString()), Copied);
        cancellationToken.ThrowIfCancellationRequested();

        // Put the copies in place...
        List<string> placed = [];
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                string destination = Path.Combine(physicalTarget, items[i].Name);
                MoveEntry(Path.Combine(stagedCopies, i.ToString()), destination, items[i].IsDirectory);
                placed.Add(destination);
            }

            // ...and, for a move, take the originals away
            if (kind == TransferKind.Move)
                TrashOriginals(items, trashOf, kind, _ => { });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The originals are back where they were by now (TrashOriginals puts them back itself), so the copies are all that is left to remove
            foreach (string destination in placed)
                DeleteEntry(destination);

            if (e is IOException && placed.Count < items.Count && Path.Exists(Path.Combine(physicalTarget, items[placed.Count].Name)))
                throw new TransferException(StatusCodes.Status409Conflict,
                    texts.CreatedInTheMeantime(items[placed.Count].Name));
            throw;
        }

        // The move is done; what the user doesn't know of goes back where it was
        if (kind == TransferKind.Move)
            PutBackWhatStaysBehind(items, trashOf);
    }

    /// <summary>
    /// After a move, puts what stays behind (<see cref="TransferItem.StaysBehind"/>) back from the trash where it was, in the directories
    /// it was in, made again, each with the configuration it had (which holds what it says about the entries in it, being listed among
    /// that). If that fails, the trash is kept, so that nothing is lost.
    /// </summary>
    private void PutBackWhatStaysBehind(List<TransferItem> items, string[] trashOf)
    {
        for (int i = 0; i < items.Count; i++)
        {
            foreach (string hidden in items[i].StaysBehind)
            {
                try
                {
                    // The directories on the way, outermost first (the moved directory itself among them), with their configurations
                    string[] names = hidden.Split(Path.DirectorySeparatorChar);
                    for (int depth = 0; depth < names.Length; depth++)
                    {
                        string relative = Path.Combine(names[..depth]);
                        string directory = Path.Combine(items[i].Source, relative);
                        _ = Directory.CreateDirectory(directory);
                        string trashedConfig = Path.Combine(trashOf[i], relative, PathService.ConfigFileName);
                        string config = Path.Combine(directory, PathService.ConfigFileName);
                        if (File.Exists(trashedConfig) && !File.Exists(config))
                            File.Move(trashedConfig, config);
                    }

                    string from = Path.Combine(trashOf[i], hidden);
                    MoveEntry(from, Path.Combine(items[i].Source, hidden), Directory.Exists(from));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    logger.LogCritical(e, "Could not put {hidden} back from {trash} into {source} after a move", hidden, trashOf[i], items[i].Source);
                    throw new TransferException(StatusCodes.Status500InternalServerError, texts.MoveNotTidiedUp, keepsStaging: true);
                }
            }
        }
    }

    /// <summary>
    /// Renames the originals into the trash folders (<paramref name="trashOf"/>, one path for each, in its own location). If one can't be
    /// (e.g. it is open elsewhere), the ones already renamed are put back and the exception is rethrown.
    /// </summary>
    private void TrashOriginals(List<TransferItem> items, string[] trashOf, TransferKind kind, Action<double> reportProgress)
    {
        List<int> trashed = [];
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                MoveEntry(items[i].Source, trashOf[i], items[i].IsDirectory);
                trashed.Add(i);
                reportProgress((double)trashed.Count / items.Count);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (int i in trashed)
            {
                try
                {
                    MoveEntry(trashOf[i], items[i].Source, items[i].IsDirectory);
                }
                catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
                {
                    // Extremely unlikely (a rename just worked the other way round). For a move the copies stay in place, so nothing is lost
                    // either way, and the staging folder is kept for whoever has to sort it out.
                    logger.LogCritical(restoreError, "Could not put {source} back from {trash}", items[i].Source, trashOf[i]);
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

    private void DeleteStaging(string staging)
    {
        try
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not delete the temporary folder {staging} of a transfer", staging);
        }
    }

    /// <summary>
    /// Copies the entry, and of a directory exactly the contents the planner checked (nothing hidden from the user, nothing that came later).
    /// </summary>
    /// <param name="copied">Told the <see cref="WorkOf"/> each entry once it is copied.</param>
    private static void CopyEntry(TransferItem item, string destination, Action<long> copied)
    {
        if (!item.IsDirectory)
        {
            File.Copy(item.Source, destination);
            copied(WorkOf(item.Source, isDirectory: false));
            return;
        }

        _ = Directory.CreateDirectory(destination);
        copied(WorkOf(item.Source, isDirectory: true));
        foreach (InsideEntry entry in item.Contents)
        {
            string entryDestination = Path.Combine(destination, entry.RelativePath);
            if (entry.IsDirectory)
                _ = Directory.CreateDirectory(entryDestination);
            else
                File.Copy(entry.Path, entryDestination);
            copied(WorkOf(entry.Path, entry.IsDirectory));
        }
    }

    /// <summary>
    /// How much copying the entry is, for the progress: the size of a file, plus one for every entry, so that empty files and directories count
    /// too.
    /// </summary>
    private static long WorkOf(string physical, bool isDirectory)
        => isDirectory ? 1 : new FileInfo(physical).Length + 1;

    private static void MoveEntry(string source, string destination, bool isDirectory)
    {
        if (isDirectory)
            Directory.Move(source, destination);
        else
            File.Move(source, destination);
    }

    private void DeleteEntry(string physical)
    {
        try
        {
            if (Directory.Exists(physical))
                Directory.Delete(physical, recursive: true);
            else
                File.Delete(physical);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not remove {path} while undoing a transfer", physical);
        }
    }
}
