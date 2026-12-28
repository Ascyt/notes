using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.SelectedRedirects;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Features.Components.Transfer;

public interface ITransferService
{
    /// <summary>
    /// Copies or moves the entries (virtual paths) into the directory, or deletes them (the directory is then only the one the user is
    /// looking at). All or nothing: everything is checked first, and if anything fails while doing it, what was done so far is undone.
    /// </summary>
    /// <param name="began">Told, as it begins, what says how far it gets, and which operation it is.</param>
    /// <param name="operationId">The id the page that waits for it knows it by (<see cref="Operations.StorageOperations.IdNamedBy"/>).</param>
    /// <param name="redirects">The redirects that were selected with the entries. (Without any entries, <see cref="RedirectTransfer.RunAloneAsync"/>.)</param>
    Task<TransferResult> RunAsync(ClaimsPrincipal user, TransferKind kind, string physicalTarget, IReadOnlyList<string> virtualPaths,
        Action<WorkProgress, Operations.StorageOperation>? began = null, Guid? operationId = null, RedirectsToTransfer? redirects = null);
}

/// <summary>
/// Copies, moves and deletes files and directories as a transaction: the <see cref="TransferPlanner"/> checks everything without touching
/// anything, then the <see cref="TransferExecutor"/> does it and undoes it all if it fails. Both happen under the locks of what it takes and of
/// the names that gets (<see cref="EntryLocks"/>), so nothing there can change in between and no other operation sees a transfer half done. The
/// settings of the directories it takes from and puts into are only locked while it does that, so that a long copy holds up nothing else there
/// (docs/development/storage-operations.md, What is locked meanwhile). Turns the outcome into a <see cref="TransferResult"/>.
/// </summary>
/// <remarks>
/// Passwords travel with what they protect, unlike permissions (<see cref="CarryPasswords"/>): otherwise copying something would be a way
/// around its password.
/// </remarks>
public sealed class TransferService(TransferTexts texts, TransferPlanner planner, TransferExecutor executor, EntryLocks entryLocks,
    FolderConfigStore configs, HistoryService history, PasswordLocks passwordLocks, EntryLocations locations, IPathService paths,
    ZippedFolders.Problems.FolderProblemFinder problemFinder, ZippedFolders.ArchivedFolders archives, ZippedFolders.FolderUnzipper unzipper,
    ZippedFolders.FolderUses folderUses, ZippedFolders.ZippedContentsReader zippedContents, ZippedFolders.ArchivingReconciler reconciler, ZippedFolders.FolderZipper zipper, ZippedFolders.UnzippedCopyMover copyMover, AccessTree tree,
    EntryTexts entryTexts, ProblemsForUsers problems, Keywords.TransferredKeywords keywords, ILogger<TransferService> logger,
    Operations.StorageOperations operations, IHostApplicationLifetime lifetime, RedirectTransfer redirectTransfer) : ITransferService
{
    public async Task<TransferResult> RunAsync(ClaimsPrincipal user, TransferKind kind, string physicalTarget,
        IReadOnlyList<string> virtualPaths, Action<WorkProgress, Operations.StorageOperation>? began = null, Guid? operationId = null,
        RedirectsToTransfer? redirects = null)
    {
        redirects ??= RedirectsToTransfer.None;
        if (operations.WhyNoneMayBegin is { } switchedOff)
            return new TransferResult(StatusCodes.Status409Conflict, switchedOff);

        // In the list of operations while it runs (also while it waits for the lock), where it can be cancelled while that changes nothing
        using WorkProgress work = new(kind switch
        {
            TransferKind.Copy => WorkSteps.Copying,
            TransferKind.Delete => WorkSteps.Deleting,
            _ when StaysInLocation(physicalTarget, virtualPaths) => WorkSteps.MovingWithinLocation,
            _ => WorkSteps.MovingToOtherLocation
        }, lifetime.ApplicationStopping);
        // (What a move or delete takes is where it works too, for the pages that have it open; a copy leaves it as it is. Announced once it is
        // checked, or something is unzipped for that: a request that is refused is only answered.)
        using Operations.RunningOperation operation = operations.Begin(kind switch
            {
                TransferKind.Copy => Operations.OperationKind.Copying,
                TransferKind.Move => Operations.OperationKind.Moving,
                _ => Operations.OperationKind.Deleting
            }, physicalTarget, work, user, alsoAt: kind == TransferKind.Copy ? null : virtualPaths, announced: false, id: operationId,
            entries: EntriesOf(kind, physicalTarget, virtualPaths));
        began?.Invoke(work, operation.Operation);
        TransferResult result;
        try
        {
            result = await TransferUnderLockAsync();
        }
        catch (OperationCanceledException) when (work.Token.IsCancellationRequested)
        {
            // Stopped (or the app is) while it waited, unzipped, checked, zipped or copied: nothing changed (the staging copies are deleted)
            result = new TransferResult(StatusCodes.Status409Conflict, texts.Cancelled) { IsCancelled = true };
        }
        if (result.IsSuccess && kind != TransferKind.Copy)
            problemFinder.ForgetProblemsOfGone();
        // (A refusal of the request is a failure too: nothing was transferred)
        operation.EndAs(result.IsSuccess
            ? new Operations.OperationEnd(Operations.OperationOutcome.Done)
                { Entries = virtualPaths.Count + redirects.Selected.Count, Message = result.LeftOutUnreadable ? texts.LeftOutUnreadable : null }
            : result.IsCancelled ? new Operations.OperationEnd(Operations.OperationOutcome.Stopped)
            : new Operations.OperationEnd(Operations.OperationOutcome.Failed, result.FailedAs) { Message = result.Message });
        return result;

        async Task<TransferResult> TransferUnderLockAsync()
        {
            // The unzipped folders it takes from and puts into aren't zipped meanwhile, which the request sees to only as long as it runs
            using IDisposable uses = await folderUses.UseThoseWithAsync(DirectoriesOf(kind, physicalTarget, virtualPaths), work);
            // Once started, a transfer is never abandoned half way because the request that asked for it went away
            using (await entryLocks.EnterAsync(LockedPaths(kind, physicalTarget, virtualPaths, redirects), work))
            {
                work.ThrowIfCancelled();
                // The target may have been made an archived folder while this waited: then it is in its unzipped copy now
                if (kind != TransferKind.Delete)
                {
                    physicalTarget = archives.WhereItIsNow(physicalTarget);
                    // What is being created there now has its name by the time that is checked, rather than when everything was copied
                    using (await entryLocks.EnterAheadAsync([configs.ConfigPathOf(physicalTarget)], work)) { }
                }

                return kind == TransferKind.Copy ? await CopyAsync() : await MoveOrDeleteAsync();
            }
        }

        // What is in the archived folders it takes is checked and copied as for any directory: they are unzipped for that (those the user may
        // open), and stay so until it is done. The copy is a normal directory (archiving is a setting of the folder).
        async Task<TransferResult> CopyAsync()
        {
            List<string> sources = [.. virtualPaths.Select(paths.ToPhysicalPath).OfType<string>()];
            work.Begin(WorkPhases.UnzippingInside);
            try
            {
                await unzipper.UnzipAllAtOrBelowAsync(sources, folder => tree.CanOpen(user, folder) && passwordLocks.FirstLocked(folder) is null,
                    operation.Operation);
            }
            catch (IOException) when (problems.WhyNotOpened(user, sources) is not null)
            {
                return NeedsAttention(problems.WhyNotOpened(user, sources)!);
            }
            catch (IOException e)
            {
                logger.LogError(e, "An archived folder of a copy into {target} could not be unzipped", physicalTarget);
                return new TransferResult(StatusCodes.Status500InternalServerError, texts.ArchivedFolderUnzipFailed)
                    { FailedAs = Operations.OperationReason.Unknown };
            }

            using (await folderUses.UseAllAroundAsync(sources, work))
            {
                work.Begin(WorkPhases.CheckingEntries);
                TransferPlan plan;
                try
                {
                    plan = await Task.Run(PlanAll);
                }
                catch (TransferException e)
                {
                    return new TransferResult(e.StatusCode, e.Message);
                }
                operation.Announce();
                TransferResult copied = await Task.Run(() => Run(user, kind, physicalTarget, plan, work, redirects, virtualPaths));
                // Below an onLowestLevel folder, what holds files now is archived right away
                await reconciler.ArchiveLowestLevelAfterChangeAsync(physicalTarget);
                return copied;
            }
        }

        // They go as their folders (archive and configuration), so a moved one stays archived: what is in a zipped one is read from its archive
        // for the check, one that is unzipped is checked in its copy. That goes along, or is zipped first for another location. None is unzipped
        // from the check until it is done.
        async Task<TransferResult> MoveOrDeleteAsync()
        {
            List<string> sources = [.. virtualPaths.Select(paths.ToPhysicalPath).OfType<string>()];
            FolderChange change = kind == TransferKind.Delete ? FolderChange.Delete : FolderChange.MoveOrRename;
            work.Begin(WorkPhases.CheckingEntries);
            if (await RefusedByProblemAsync() is { } needsAttention)
                return needsAttention;

            ZippedFolders.ZippedContents zipped;
            try
            {
                zipped = await zippedContents.ReadAsync(user, change, sources, work);
            }
            catch (ZippedFolders.FolderNeedsAttentionException e)
            {
                return NeedsAttention(e.Message);
            }
            catch (ZippedFolders.ArchivePasswordNeededException e)
            {
                return NeedsPassword(e);
            }
            catch (IOException e)
            {
                logger.LogError(e, "What is in an archived folder of a {kind} into {target} could not be read", kind, physicalTarget);
                return new TransferResult(StatusCodes.Status500InternalServerError, texts.ArchivedFolderUnreadable)
                    { FailedAs = Operations.OperationReason.Unknown };
            }

            using (zipped)
            {
                TransferPlan plan;
                try
                {
                    plan = await Task.Run(() =>
                    {
                        using IDisposable shown = zipped.Show();
                        TransferPlan checkedPlan = PlanAll();
                        // (What is only shown isn't there to be moved: the folder itself is)
                        return checkedPlan with { Items = [.. checkedPlan.Items.Select(item => item with { Source = archives.OuterOf(item.Source) })] };
                    });
                }
                catch (TransferException e)
                {
                    return new TransferResult(e.StatusCode, e.Message);
                }
                zipped.StopUsingCopies();
                operation.Announce();

                try
                {
                    Task<TransferResult> RunWith(IReadOnlyList<string> archived)
                        => Task.Run(() => Run(user, kind, physicalTarget,
                            plan with { Items = [.. plan.Items.Select(item => AsZipped(item, archived))] }, work, redirects, virtualPaths));
                    List<string> folders = [.. plan.Items.Select(item => item.Source)];
                    TransferResult result;
                    if (kind == TransferKind.Delete || await Task.Run(() => GoAlong(plan.Items, physicalTarget)))
                        result = await copyMover.WhileCarriedAsync([.. plan.Items.Select(item => new ZippedFolders.EntryMove(item.Source,
                            kind == TransferKind.Delete ? null : Path.Combine(physicalTarget, item.Name)))], RunWith, done => done.IsSuccess, work, zipped);
                    else
                    {
                        work.Begin(WorkPhases.ZippingInside);
                        result = await zipper.WhileZippedAsync(folders, _ => RunWith(archives.ArchivedAtOrBelow(folders)), operation.Operation, zipped);
                    }

                    // One archived by an onLowestLevel folder above that was moved out from under it is an ordinary folder again where it is now
                    // (and one moved under such a folder may be archived by it)
                    if (kind == TransferKind.Move)
                    {
                        foreach (TransferItem item in plan.Items.Where(item => item.IsDirectory))
                            _ = await reconciler.ReconcileAsync(Path.Combine(physicalTarget, item.Name));
                        await reconciler.ArchiveLowestLevelAfterChangeAsync(physicalTarget);
                    }
                    return result;
                }
                catch (ZippedFolders.ArchivePasswordNeededException e)
                {
                    return NeedsPassword(e);
                }
                catch (IOException e)
                {
                    logger.LogWarning(e, "The archived folders of a {kind} into {target} could not be taken along", kind, physicalTarget);
                    return await RefusedByProblemAsync()
                           ?? new TransferResult(StatusCodes.Status409Conflict, entryTexts.InUse) { FailedAs = Operations.OperationReason.InUse };
                }
            }

            // What needs attention in what it takes is looked for now, as it may be changed on the server at any time. (A copy leaves it as it is.)
            async Task<TransferResult?> RefusedByProblemAsync()
                => await Task.Run(() => problems.WhyNotChanged(user, change, sources), work.Token) is { } refused ? NeedsAttention(refused) : null;
        }

        // (The redirects are checked again once they are written: their configurations aren't locked yet)
        TransferPlan PlanAll()
        {
            TransferPlan plan = planner.Plan(user, kind, physicalTarget, virtualPaths, work.Token,
                withOthers: kind == TransferKind.Move && redirectTransfer.AnyFromElsewhere(physicalTarget, redirects));
            _ = redirectTransfer.Check(user, kind, physicalTarget, redirects, virtualPaths);
            return plan;
        }

        static TransferResult NeedsAttention(string message)
            => new(StatusCodes.Status409Conflict, message) { FailedAs = Operations.OperationReason.NeedsAttention };

        static TransferResult NeedsPassword(ZippedFolders.ArchivePasswordNeededException needed)
            => new(StatusCodes.Status403Forbidden, needed.Message) { PasswordNeeded = needed, FailedAs = Operations.OperationReason.NeedsPassword };
    }

    /// <summary>
    /// Whether what is moved stays in the location it is in (the root or a bridge), where it is only renamed: for the steps it has, which are
    /// known when it begins.
    /// </summary>
    private bool StaysInLocation(string physicalTarget, IReadOnlyList<string> virtualPaths)
        => virtualPaths.Select(paths.ToPhysicalPath).OfType<string>()
            .All(source => locations.LocationOf(archives.OuterOf(source)) == locations.LocationOf(physicalTarget));

    /// <summary>
    /// Whether what is unzipped at or in the items can go along with a move: they are all only renamed. (Without anything unzipped there is
    /// nothing to zip first either.)
    /// </summary>
    private bool GoAlong(List<TransferItem> items, string physicalTarget)
    {
        if (!items.Any(item => item.IsDirectory && copyMover.HoldsUnzipped(item.Source)))
            return true;
        List<string> archived = archives.ArchivedAtOrBelow(items.Select(item => item.Source));
        return items.All(item => executor.GoesByRename(AsZipped(item, archived), physicalTarget));
    }

    /// <summary>
    /// What a transfer locks from beginning to end: what it takes, and the names that gets, each with all that is in it. Not the directories
    /// they are in, where anything else can go on. If redirects are taken out of configurations, also all settings that change: those of the
    /// directories of the redirects can't be taken at the end like the others, as another transfer that waits for this one may hold such a directory.
    /// </summary>
    private List<string> LockedPaths(TransferKind kind, string physicalTarget, IReadOnlyList<string> virtualPaths, RedirectsToTransfer redirects)
    {
        List<string> sources = [.. virtualPaths.Select(paths.ToPhysicalPath).OfType<string>()];
        List<string> locked = kind == TransferKind.Delete ? sources
            : [.. sources, .. sources.Select(source => Path.Combine(physicalTarget, locations.NameOf(source)))];
        List<string> ofRedirects = [.. redirectTransfer.ChangedConfigurations(kind, redirects)];
        return ofRedirects.Count == 0 ? locked
            : [.. locked, .. ofRedirects, .. DirectoriesOf(kind, physicalTarget, virtualPaths).Select(configs.ConfigPathOf)];
    }

    /// <summary>The directories (physical) whose entries come or go with it: those of what a move or delete takes, and the target.</summary>
    private List<string> DirectoriesOf(TransferKind kind, string physicalTarget, IReadOnlyList<string> virtualPaths)
    {
        List<string> directories = kind == TransferKind.Copy ? []
            : [.. virtualPaths.Select(paths.ToPhysicalPath).OfType<string>().Select(source => locations.ParentOf(source)).OfType<string>()];
        if (kind != TransferKind.Delete)
            directories.Add(physicalTarget);
        return directories;
    }

    /// <summary>What the listings mark meanwhile: what it takes, and what is on its way into the target.</summary>
    private List<Operations.OperationEntry> EntriesOf(TransferKind kind, string physicalTarget, IReadOnlyList<string> virtualPaths)
    {
        List<Operations.OperationEntry> entries = [.. virtualPaths.Select(taken => new Operations.OperationEntry(taken.Trim('/')))];
        if (kind == TransferKind.Delete)
            return entries;
        string target = locations.ToVirtualPath(physicalTarget);
        entries.AddRange(entries.Select(taken => taken.VirtualPath).ToList().Select(taken => new Operations.OperationEntry(
            (target == "" ? "" : target + "/") + taken[(taken.LastIndexOf('/') + 1)..], ComesFrom: taken)));
        return entries;
    }

    /// <summary>
    /// The item as it goes, its archived folders (<paramref name="archivedFolders"/>, physical) zipped or their copies taken along: what the plan found in each of them (in its copy) is now in its archive, so each goes as its settings and archive. Those go
    /// for everyone, unlike other settings: without its own, an archive would be a file like any other, which hands out what is in it.
    /// </summary>
    private static TransferItem AsZipped(TransferItem item, IReadOnlyList<string> archivedFolders)
    {
        string source = item.Source;
        if (!item.IsDirectory)
            return item;

        static bool IsAtOrInside(string relativePath, string outer)
            => outer == "" || string.Equals(relativePath, outer, StringComparison.OrdinalIgnoreCase)
               || relativePath.StartsWith(outer + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        // (One the user doesn't know of stays behind in a move, archive and all, like anything else they don't know of)
        List<string> archived = [.. archivedFolders.Where(folder => PhysicalPaths.IsSameOrInside(folder, source))
            .Select(folder => Path.GetRelativePath(source, folder)).Select(relative => relative == "." ? "" : relative)
            .Where(relative => !item.StaysBehind.Any(hidden => IsAtOrInside(relative, hidden)))];
        if (archived.Count == 0)
            return item;

        bool IsInsideArchived(InsideEntry entry)
            => archived.Any(relative => relative == "" || entry.RelativePath.StartsWith(relative + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        // (An archived one itself was found by its unzipped copy, which isn't there any more)
        List<InsideEntry> contents = [.. item.Contents.Where(entry => !IsInsideArchived(entry)).Select(entry => entry.IsDirectory
            && archived.Contains(entry.RelativePath, StringComparer.OrdinalIgnoreCase) ? entry with { Path = Path.Combine(source, entry.RelativePath) } : entry)];
        // What the user doesn't know of inside an archived folder that goes as its archive goes with it: it is in the archive
        List<string> staysBehind = [.. item.StaysBehind.Where(hidden => !archived.Any(relative => IsAtOrInside(hidden, relative)))];
        foreach (string relative in archived)
        {
            string folder = Path.Combine(source, relative);
            foreach (string ownFile in OwnFile.Names)
                if (File.Exists(Path.Combine(folder, ownFile)))
                    contents.Add(new InsideEntry(Path.Combine(folder, ownFile), Path.Combine(relative, ownFile), false));
            if (ZippedFolders.ArchivedFolders.ArchiveFileOf(folder) is { } archive)
                contents.Add(new InsideEntry(archive, Path.Combine(relative, Path.GetFileName(archive)), false));
        }
        return item with { Contents = contents, StaysBehind = staysBehind };
    }

    private TransferResult Run(ClaimsPrincipal user, TransferKind kind, string physicalTarget, TransferPlan plan, WorkProgress work,
        RedirectsToTransfer redirects, IReadOnlyList<string> virtualPaths)
    {
        TransferLeftovers? leftovers = null;
        // The settings of the directories entries come into and go from, once that happens: until all of it is told to the settings and the history
        IDisposable? commit = null;
        TransferResult result;
        try
        {
            result = Transfer();
        }
        catch (TransferException e)
        {
            // (What couldn't be put back is logged)
            result = new TransferResult(e.StatusCode, e.Message)
            {
                FailedAs = e.StatusCode >= StatusCodes.Status500InternalServerError
                    ? Operations.OperationReason.Unknown
                    : Operations.OperationReason.ToldElsewhere
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The exception's message names paths on the server, which are for the log only
            logger.LogError(e, "{kind} into {target} failed", kind, physicalTarget);
            result = new TransferResult(StatusCodes.Status500InternalServerError,
                texts.FailedAndUndone(kind switch { TransferKind.Copy => WhatIsDone.Copy, TransferKind.Move => WhatIsDone.Move, _ => WhatIsDone.Delete }))
                { FailedAs = Operations.OperationEnd.ReasonOf(e) };
        }
        finally
        {
            commit?.Dispose();
        }
        leftovers?.Delete();
        return result;

        TransferResult Transfer()
        {
            (List<string> entries, List<string> settings) = ChangedPaths(kind, physicalTarget, plan.Items);
            history.BeforeChange(user, entries);
            // (Found before: a move takes the originals, and their entries, away)
            List<CarriedPassword> passwords = kind == TransferKind.Delete ? [] : PasswordsOf(physicalTarget, plan.Items);
            Keywords.TransferredKeywords.Before keywordsBefore = keywords.Find(kind, physicalTarget, plan.Items);
            TransferException? notUndone = null;
            Action? undoRedirects = null;
            try
            {
                leftovers = executor.Execute(kind, physicalTarget, plan.Items, work, beforeCommit: () =>
                {
                    if (commit is not null)
                        return;
                    // (On a thread of the pool, for a moment: whoever holds them only makes an entry)
                    commit = entryLocks.EnterAheadAsync(DirectoriesOf(kind, physicalTarget, plan.Items).Select(configs.ConfigPathOf), work)
                        .GetAwaiter().GetResult();
                    history.BeforeChange(user, settings);
                    // (Before the entries, as it is easier to undo)
                    if (redirects.Selected.Count > 0)
                        undoRedirects = redirectTransfer.Write(user, kind, physicalTarget, redirects, virtualPaths);
                });
            }
            // (It failed and something stayed where it went: that must have its password there too, before this is told)
            catch (TransferException e) when (e.StatusCode >= StatusCodes.Status500InternalServerError)
            {
                notUndone = e;
                undoRedirects?.Invoke();
            }
            catch
            {
                undoRedirects?.Invoke();
                throw;
            }
            finally
            {
                // (Also after a failure, which puts things back: the disk is what counts. Before anything reads the configurations again.)
                IndexTransferred(kind, physicalTarget, plan.Items);
            }
            KeepFileEntriesInStep(kind, physicalTarget, plan.Items);
            CarryPasswords(notUndone is null ? passwords : [.. passwords.Where(password => Path.Exists(password.Destination))]);
            keywords.Carry(keywordsBefore);
            history.AfterChange(user, [.. entries, .. settings], kind == TransferKind.Delete ? HistoryChangeKind.Delete : HistoryChangeKind.Change);
            if (notUndone is not null)
                throw notUndone;
            return TransferResult.Success with { LeftOutUnreadable = plan.LeftOutUnreadable };
        }
    }

    /// <summary>As the other <see cref="DirectoriesOf(TransferKind, string, IReadOnlyList{string})"/>, for what the plan found.</summary>
    private List<string> DirectoriesOf(TransferKind kind, string physicalTarget, IEnumerable<TransferItem> items)
    {
        List<string> directories = kind == TransferKind.Copy ? [] : [.. items.Select(item => locations.ParentOf(item.Source)).OfType<string>()];
        if (kind != TransferKind.Delete)
            directories.Add(physicalTarget);
        return directories;
    }

    /// <summary>Tells the configurations' index of the directories that came and went (their configurations, and those inside, with them).</summary>
    private void IndexTransferred(TransferKind kind, string physicalTarget, IEnumerable<TransferItem> items)
    {
        foreach (TransferItem item in items.Where(item => item.IsDirectory))
        {
            if (kind != TransferKind.Copy)
                configs.TreeChanged(item.Source);
            if (kind != TransferKind.Delete)
                configs.TreeChanged(Path.Combine(physicalTarget, item.Name));
        }
    }

    /// <summary>What the transfer changes: the entries that go away or come in, and the settings whose file entries change with them.</summary>
    private (List<string> Entries, List<string> Settings) ChangedPaths(TransferKind kind, string physicalTarget, IEnumerable<TransferItem> items)
    {
        List<string> changed = [];
        List<string> settings = [];
        foreach (TransferItem item in items)
        {
            if (kind != TransferKind.Copy)
                changed.Add(item.Source);
            if (kind != TransferKind.Delete)
                changed.Add(Path.Combine(physicalTarget, item.Name));
            if (!item.IsDirectory && kind != TransferKind.Copy)
                settings.AddRange(configs.SettingsPathsOf(Path.GetDirectoryName(item.Source)!));
            if (!item.IsDirectory && kind != TransferKind.Delete)
                settings.AddRange(configs.SettingsPathsOf(physicalTarget));
        }

        return (changed, [.. settings.Distinct(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>A password that goes with a transferred entry (or one inside it) to where it goes.</summary>
    private sealed record CarriedPassword(Protection From, string Destination, bool IsDirectory);

    /// <summary>
    /// The passwords of the transferred entries and of everything that is transferred inside them, with where each goes: the directories
    /// (outermost first) before the files, so a file's folder has its configuration first.
    /// </summary>
    private List<CarriedPassword> PasswordsOf(string physicalTarget, IEnumerable<TransferItem> items)
    {
        List<CarriedPassword> passwords = [];
        void Add(string source, string destination, bool isDirectory)
        {
            string? hash = isDirectory
                ? configs.Get(source).Config?.PasswordHash
                : configs.Get(locations.ParentOf(source)!).Config?.FindFile(Path.GetFileName(source))?.PasswordHash;
            // (A directory's is keyed as PasswordLocks keys it: an archived folder's by the folder, also from its unzipped copy)
            string protectedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
            if (hash is not null)
                passwords.Add(new CarriedPassword(new Protection(isDirectory ? locations.ConfigDirectoryOf(protectedPath) : protectedPath, hash),
                    destination, isDirectory));
        }

        foreach (TransferItem item in items)
        {
            string destination = Path.Combine(physicalTarget, item.Name);
            Add(item.Source, destination, item.IsDirectory);
            foreach (InsideEntry inside in item.Contents)
                Add(inside.Path, Path.Combine(destination, inside.RelativePath), inside.IsDirectory);
        }

        return [.. passwords.OrderBy(password => !password.IsDirectory)];
    }

    /// <summary>
    /// Gives each transferred entry the password it had. One that can't be given it is logged as an error: the entry is there without it.
    /// Whoever had one unlocked has it unlocked where it went.
    /// </summary>
    private void CarryPasswords(List<CarriedPassword> passwords)
    {
        foreach (CarriedPassword password in passwords)
        {
            bool carried = password.IsDirectory
                ? configs.DirectoryPasswordCarried(password.Destination, password.From.Hash)
                : configs.FilePasswordCarried(Path.GetDirectoryName(password.Destination)!, Path.GetFileName(password.Destination),
                    password.From.Hash);
            if (carried)
                passwordLocks.Moved(password.From, password.Destination);
            else
                logger.LogError("{destination} was transferred, but could not be given the password it had: it is not protected by it", password.Destination);
        }
    }

    /// <summary>
    /// The files that were transferred get their entry in the permissions of the folder they went to (a new one that changes nothing: the
    /// permissions of a file don't travel), and the ones that went away lose theirs. Directories need nothing: the permissions of one are in
    /// the directory, and travel with it for those who may move them (see <see cref="AccessTree.Walk"/>).
    /// </summary>
    private void KeepFileEntriesInStep(TransferKind kind, string physicalTarget, IEnumerable<TransferItem> items)
    {
        foreach (TransferItem item in items.Where(item => !item.IsDirectory))
        {
            // (Looked at on disk, as one that couldn't be fully undone has some of them in one place and some in the other)
            if (kind != TransferKind.Copy && !File.Exists(item.Source))
                configs.FileRemoved(Path.GetDirectoryName(item.Source)!, item.Name);
            if (kind != TransferKind.Delete && File.Exists(Path.Combine(physicalTarget, item.Name)))
                configs.FileAdded(physicalTarget, item.Name);
        }

        // A move that left something behind left the configurations of its directories too, with the entries of the files that went
        if (kind != TransferKind.Move)
            return;
        foreach (TransferItem item in items.Where(item => item.IsDirectory && Directory.Exists(item.Source)))
            foreach (InsideEntry moved in item.Contents.Where(entry => !entry.IsDirectory))
            {
                string left = Path.Combine(item.Source, moved.RelativePath);
                if (Directory.Exists(Path.GetDirectoryName(left)) && !File.Exists(left))
                    configs.FileRemoved(Path.GetDirectoryName(left)!, Path.GetFileName(left));
            }
    }
}
