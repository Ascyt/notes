using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Bridges;
using Notes.Features.Components.Transfer;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;

namespace Notes.Features.Components.Rename;

/// <summary>
/// Answers <c>?rename=&lt;name&gt;</c>: renames the file or directory and returns where it is now (as an address). Renaming is moving within
/// the same directory, so it needs the same permissions as a move (see <see cref="TransferPlanner.CheckRename"/>).
/// </summary>
public sealed class RenameHandler(EntryLocations locations, IPathService path, TransferPlanner planner, EntryLocks entryLocks,
    FolderConfigStore configs, HistoryService history, EntryTexts entryTexts, NameTexts nameTexts, Passwords.PasswordUnlocks unlocks,
    ZippedFolders.ArchivedFolders archives, ZippedFolders.ZippedContentsReader zippedContents,
    ZippedFolders.Problems.FolderProblemFinder problemFinder, ZippedFolders.FolderZipper zipper, TransferTexts transferTexts,
    ZippedFolders.ArchivePasswordPrompt passwordPrompt, ZippedFolders.Problems.ProblemsForUsers problems,
    Operations.StorageOperations operations, ILogger<RenameHandler> logger) : IEntryPostAction
{
    public const string RenameParameter = "rename";

    public string Parameter => RenameParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (ClaimsPrincipal user, string virtualPath, string physicalPath, string requestedName) = (request.User, request.VirtualPath,
            request.PhysicalPath, request.Value);
        if (virtualPath == "")
            return new BadRequestObjectResult(entryTexts.RootCantBeRenamed);
        if (NewNames.Check(requestedName, out string newName) is { } invalid)
            return new BadRequestObjectResult(nameTexts.Problem(invalid));
        if (operations.WhyNoneMayBegin is { } switchedOff)
            return new ConflictObjectResult(switchedOff);

        // The entry with all that is in it, its new name, and the configuration of its directory (with the file's entry): not the whole
        // directory, which would be all of the tree for an entry at the top
        string parent = locations.ParentOf(physicalPath) ?? physicalPath;

        // In the list of operations while it runs, from before it waits for the lock: another operation may hold it for long, and what is
        // unzipped in a directory is zipped for it. Never announced by itself: a rename alone is done at once, and only told if something is
        // zipped for it. It can be cancelled until the entry is renamed.
        using WorkProgress work = new(WorkSteps.Renaming);
        using Operations.RunningOperation operation = operations.Begin(Operations.OperationKind.Renaming, physicalPath, work, user,
            announced: false, id: Operations.StorageOperations.IdNamedBy(request.Request));
        // (Until it is done; a refusal is told to who asked for it)
        operation.EndAs(new Operations.OperationEnd(Operations.OperationOutcome.Failed, Operations.OperationReason.ToldElsewhere));
        try
        {
            return await RenameUnderLockAsync();
        }
        catch (OperationCanceledException) when (work.IsCancelled)
        {
            operation.EndAs(Operations.OperationOutcome.Stopped);
            return new ConflictObjectResult(transferTexts.Cancelled);
        }

        async Task<IActionResult> RenameUnderLockAsync()
        {
            using IDisposable held = await entryLocks.EnterAsync([physicalPath, Path.Combine(parent, newName), configs.ConfigPathOf(parent)], work);
            work.ThrowIfCancelled();
            bool isDirectory = Directory.Exists(physicalPath);
            if (!isDirectory && !File.Exists(physicalPath))
                return new NotFoundObjectResult(entryTexts.PathNotFound);

            // (A bridge is never renamed, the planner refuses it, but where it is mounted is what the directory above has)
            string directory = locations.ParentOf(physicalPath)!;
            string newPhysicalPath = Path.Combine(directory, newName);
            // Differing only in case is the same entry, so that is allowed. (The user can see all names in the directory: they can see this entry.)
            if (!locations.IsFree(newPhysicalPath) && !string.Equals(newPhysicalPath, physicalPath, StringComparison.OrdinalIgnoreCase))
                return new ConflictObjectResult(entryTexts.NameTaken);

            work.Begin(WorkPhases.CheckingEntries);
            if (!isDirectory)
                return WhyNotAllowed() ?? RenameNow(physicalPath);

            // What is in the archived folders in it (or that it is) is checked as for any directory: what is in a zipped one is read from its
            // archive for that, one that is unzipped is checked in its copy. None is unzipped from then on until it is renamed.
            if (WhyNotRenamed() is { } needsAttention)
                return needsAttention;
            ZippedFolders.ZippedContents zipped;
            try
            {
                zipped = await zippedContents.ReadAsync(user, ZippedFolders.Problems.FolderChange.MoveOrRename, [physicalPath], work);
            }
            catch (ZippedFolders.FolderNeedsAttentionException e)
            {
                return new ConflictObjectResult(e.Message);
            }
            catch (ZippedFolders.ArchivePasswordNeededException e)
            {
                return AskForPassword(e);
            }
            catch (IOException e)
            {
                logger.LogError(e, "What is in an archived folder in {path} could not be read for a rename", physicalPath);
                operation.EndAs(Operations.OperationOutcome.Failed);
                return new ObjectResult(transferTexts.ArchivedFolderUnreadable) { StatusCode = StatusCodes.Status500InternalServerError };
            }

            using (zipped)
            {
                using (zipped.Show())
                    if (WhyNotAllowed() is { } refused)
                        return refused;
                zipped.StopUsingCopies();

                // What is unzipped at or in it is mounted where it is now: zipped first, it moves with it as its archive. The entry is then the
                // folder itself, next to its archive, rather than its unzipped copy.
                work.Begin(WorkPhases.ZippingInside);
                try
                {
                    return await zipper.WhileZippedAsync([physicalPath], folders => Task.FromResult(RenameNow(folders[0])), operation.Operation, zipped);
                }
                catch (ZippedFolders.ArchivePasswordNeededException e)
                {
                    return AskForPassword(e);
                }
                catch (IOException e)
                {
                    logger.LogWarning(e, "What is archived in {path} could not be zipped for a rename", physicalPath);
                    if (WhyNotRenamed() is { } changed)
                        return changed;
                    operation.EndAs(new Operations.OperationEnd(Operations.OperationOutcome.Failed, Operations.OperationReason.InUse));
                    return new ConflictObjectResult(entryTexts.InUse);
                }
            }

            // (Also checks the length of the new path of everything in the tree)
            IActionResult? WhyNotAllowed()
            {
                try
                {
                    planner.CheckRename(user, archives.WhereItIsNow(physicalPath), isDirectory, newPhysicalPath, work.Token);
                    return null;
                }
                catch (TransferException e)
                {
                    return new ObjectResult(e.Message) { StatusCode = e.StatusCode };
                }
            }

            IActionResult AskForPassword(ZippedFolders.ArchivePasswordNeededException needed)
            {
                operation.EndAs(new Operations.OperationEnd(Operations.OperationOutcome.Stopped, Operations.OperationReason.NeedsPassword));
                return passwordPrompt.Ask(request.Context, needed, physicalPath);
            }

            IActionResult RenameNow(string entry)
            {
                work.Finish();
                work.Begin(WorkPhases.RenamingEntry);
                IActionResult renamed = Rename(request.Context, user, directory, entry, newPhysicalPath, isDirectory);
                operation.Operation.MovedTo = newPhysicalPath;
                operation.EndAs(Operations.OperationOutcome.Done);
                problemFinder.ForgetProblemsOfGone();
                return renamed;
            }

            // What needs attention in it is looked for now, as it may be changed on the server at any time
            IActionResult? WhyNotRenamed()
                => problems.WhyNotChanged(user, ZippedFolders.Problems.FolderChange.MoveOrRename, [physicalPath]) is { } refused
                    ? new ConflictObjectResult(refused)
                    : null;
        }
    }

    private IActionResult Rename(HttpContext context, ClaimsPrincipal user, string directory, string physicalPath, string newPhysicalPath,
        bool isDirectory)
    {
        string[] changed = isDirectory
            ? [physicalPath, newPhysicalPath]
            : [physicalPath, newPhysicalPath, .. configs.SettingsPathsOf(directory)];
        history.BeforeChange(user, changed);
        if (isDirectory)
        {
            // (Its own configuration file is in it, and goes along in the same step)
            Directory.Move(physicalPath, newPhysicalPath);
            configs.TreeMoved(physicalPath, newPhysicalPath);
        }
        else
            RenameFile(directory, physicalPath, newPhysicalPath);
        history.AfterChange(user, changed, HistoryChangeKind.Change);
        // Its passwords went along (in its configuration, or its entry), and so does what was unlocked of them
        unlocks.TreeMoved(context, physicalPath, newPhysicalPath);

        return new ContentResult { Content = VirtualPaths.ToAddress(path.ToVirtualPath(newPhysicalPath)) };
    }

    /// <summary>Renames the file with its entry in the configuration of the folder, so that it has its own permissions all the time.</summary>
    private void RenameFile(string directory, string physicalPath, string newPhysicalPath)
    {
        string oldName = Path.GetFileName(physicalPath);
        string newName = Path.GetFileName(newPhysicalPath);
        configs.FileRenaming(directory, oldName, newName);
        try
        {
            File.Move(physicalPath, newPhysicalPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The entry made for the new name must not stay behind for a file that isn't there: a later one of that name would get it
            if (!string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase))
                configs.FileRemoved(directory, newName);
            throw;
        }

        configs.FileRenamed(directory, oldName, newName);
    }
}
