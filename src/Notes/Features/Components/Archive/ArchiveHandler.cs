using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.Download;
using Notes.Features.Components.Selection;
using Notes.Features.Editor;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.Archive;

/// <summary>
/// Body of a request for an archive: the options of the dialog (see <see cref="ArchiveOptions.Parse"/>) and, for the selection, the version of
/// it that the page showed.
/// </summary>
/// <param name="AsIs">
/// For admins: the archived folders in it (virtual paths) that go in as they are kept, their configuration and their archive, instead of what is
/// in them. The other archived folders in it are unzipped for it.
/// </param>
/// <param name="LeaveOut">The names of the app's own files that aren't to go in (<see cref="DownloadedOwnFiles"/>).</param>
public sealed record ArchiveRequest(string? Format, string? Compression, string? Password, long? Version, IReadOnlyList<string>? AsIs = null,
    IReadOnlyList<string>? LeaveOut = null);

/// <summary>An archived folder in what is downloaded, as the dialog lists it.</summary>
/// <param name="Path">Its virtual path, as <see cref="ArchiveRequest.AsIs"/> names it.</param>
/// <param name="Label">Where it is in the download: its path from the directory, or from where the selection is.</param>
/// <param name="Inside">The path of the listed archived folder it is in, if any: kept as it is, that one holds this one.</param>
public sealed record ArchivedFolderInDownload(string Path, string Label, bool Zipped, bool Encrypted, string? Inside);

/// <summary>
/// Answers <c>?archive</c>, the download as an archive with the options of the dialog (<see cref="_ArchiveModal"/>), in two steps, so that the
/// password never is in an address:
/// <list type="bullet">
/// <item><c>POST /dir?archive=directory</c> makes an archive of the directory, <c>POST ?archive=selection</c> one of the user's selection
/// (of whichever entry it is asked). It answers once the archive is made, with <c>{ "id": …, "leftOutUnreadable": bool }</c>. With
/// <c>Prefer: respond-async</c> (what the page sends) it answers at once instead, with 202 and <c>{ "id": … }</c>: a big archive takes
/// longer than a proxy waits for an answer.</item>
/// <item><c>GET ?archive=&lt;id&gt;&amp;progress</c> says how far it got: <c>{ "done": bool, "progress": 0…1 }</c>, and once it is done
/// <c>leftOutUnreadable</c>, or the refusal it ended with. A program asks every so often; the page is told instead (the live message of
/// <see cref="ArchiveLiveUpdates"/>), and names itself (<see cref="Live.LiveConnection.PageHeader"/>). One that isn't asked about for a
/// minute, while the page that asked for it isn't open either, is cancelled.</item>
/// <item><c>GET ?archive=&lt;id&gt;</c> then downloads it, for the user who made it only, until it is deleted an hour later.</item>
/// <item><c>POST /dir?archive=as-is</c>, for admins, of an archived folder: its own archive as it is kept (zipped first, if it is unzipped),
/// copied to be downloaded like the others, named after the folder. The body needs no options.</item>
/// </list>
/// The dialog lists the archived folders in it (<see cref="FoldersIn"/>). Admins may have them go in as they are kept (<see
/// cref="ArchiveRequest.AsIs"/>); for everyone else they are unzipped for it and zipped again later.
/// </summary>
public sealed class ArchiveHandler(EntryLocations locations, IPathService path, AccessTree tree, ISelectionService selection,
    PreparedArchives archives, DownloadHandler downloads, DownloadedOwnFiles downloadedOwnFiles, ArchiveTexts texts, EntryTexts entryTexts,
    ZippedFolders.ArchivedFolders archivedFolders, ZippedFolders.FolderPasswords folderPasswords, ZippedFolders.FolderZipper zipper,
    ZippedFolders.FolderUnzipper unzipper, ZippedFolders.FolderUses folderUses, ZippedFolders.ArchivePasswordPrompt passwordPrompt,
    Passwords.PasswordLocks passwordLocks, Operations.StorageOperations operations, ILogger<ArchiveHandler> logger)
    : IEntryGetAction, IEntryPostAction
{
    public const string ArchiveParameter = "archive";
    public const string AsIsValue = "as-is";

    /// <summary>Enough for the paths of thousands of folders that go in as they are kept (<see cref="ArchiveRequest.AsIs"/>).</summary>
    private const int MaxBodyBytes = 1024 * 1024;

    public string Parameter => ArchiveParameter;

    /// <summary>The directory to archive is read, and the other requests come from the page the user has open.</summary>
    public AccessNeeded Needs => AccessNeeded.Readable;

    public const string ProgressParameter = "progress";

    public Task<IActionResult> GetAsync(EntryRequest request)
    {
        if (SelectionHandler.UserIdOf(request.User) is not { } userId || !Guid.TryParse(request.Value, out Guid id))
            return Task.FromResult<IActionResult>(new BadRequestObjectResult(entryTexts.InvalidRequest));

        if (request.Request.Query.ContainsKey(ProgressParameter))
            return Task.FromResult(ProgressOf(request.User, userId, id));

        if (archives.Find(userId, id) is not { } archive)
            return Task.FromResult<IActionResult>(archives.FindJob(userId, id) is { Finished.IsCompleted: false }
                ? new ConflictObjectResult(texts.StillPreparing)
                : new NotFoundObjectResult(texts.ArchiveGone));

        return Task.FromResult<IActionResult>(new PhysicalFileResult(archive.PhysicalPath, "application/octet-stream")
        {
            FileDownloadName = archive.FileName,
            EnableRangeProcessing = true
        });
    }

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (request.Value is not ("directory" or "selection" or AsIsValue))
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        // Without an id it couldn't be downloaded by its maker alone (and the cookie scheme would answer a Forbid with a redirect)
        if (SelectionHandler.UserIdOf(request.User) is not { } userId)
            return new ObjectResult(texts.LoginRequired) { StatusCode = StatusCodes.Status403Forbidden };

        if (operations.WhyNoneMayBegin is { } switchedOff)
            return new ConflictObjectResult(switchedOff);

        if (request.Value == AsIsValue)
            return await AsIsAsync(request, userId);

        if (await ReadBodyAsync(request.Context) is not { } body
            || ArchiveOptions.Parse(body.Format, body.Compression, body.Password) is not { } options
            || body.AsIs?.Any(folder => folder is null) == true || body.LeaveOut?.Any(name => OwnFile.Of(name) is null) == true)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        // Given back once the archive is made (the job holds it), or right away if nothing is
        IDisposable? claim = archives.TryClaimMaking(userId);
        if (claim is null)
            return new ConflictObjectResult(texts.AlreadyPreparing);

        (IActionResult? refusal, Func<Task<IActionResult>>? start) prepared;
        try
        {
            prepared = Prepare(request, userId, claim, body, options);
        }
        catch
        {
            claim.Dispose();
            throw;
        }
        if (prepared.start is { } start)
            return await start();
        claim.Dispose();
        return prepared.refusal!;
    }

    /// <summary>Checks what goes into the archive, now. Returns what starts making it (and then holds the claim), or why it isn't made.</summary>
    private (IActionResult? Refusal, Func<Task<IActionResult>>? Start) Prepare(EntryRequest request, string userId, IDisposable claim,
        ArchiveRequest body, ArchiveOptions options)
    {
        // What goes in, checked now; what is inside the directories is checked as the archive gets to it, and all of it again at the end
        (ArchiveContents? contents, string? name, IReadOnlyList<string>? topLevel, IActionResult? refusal) = request.Value == "directory"
            ? OfDirectory(request, body)
            : OfSelection(request.Context, request.User, userId, body);
        if (refusal is not null)
            return (refusal, null);

        // The archived folders that go in as they are kept (admins only), and are zipped for it
        IReadOnlyList<string> requested = body.AsIs ?? [];
        List<string> keptAsIs = [];
        if (requested.Count > 0)
        {
            if (!request.User.IsInRole(AppAccess.AdminRole))
                return (new ObjectResult(texts.AsIsAdminsOnly) { StatusCode = StatusCodes.Status403Forbidden }, null);
            HashSet<string> inIt = new(archivedFolders.ArchivedAtOrBelow(topLevel!), StringComparer.OrdinalIgnoreCase);
            foreach (string virtualPath in requested)
            {
                if (path.ToPhysicalPath(virtualPath) is not { } physical || !inIt.Contains(archivedFolders.OuterOf(physical)))
                    return (new BadRequestObjectResult(texts.NotArchivedInIt), null);
                keptAsIs.Add(archivedFolders.OuterOf(physical));
            }
            if (folderPasswords.UnknownPasswordToZipAtOrBelow(keptAsIs.Select(folder => archivedFolders.MountedAt(folder)?.PhysicalPath ?? folder))
                is { } passwordNeeded)
                return (passwordPrompt.Ask(request.Context, passwordNeeded, request.PhysicalPath), null);
        }
        contents!.KeepAsIs(keptAsIs, archivedFolders.OuterOf);

        // The others in it are unzipped for it: those the user may open, with their password unlocked (the job carries the unlocks of this
        // request). A folder kept as it is, and what is in it, stays as it is.
        bool IsKeptAsIs(string folder) => keptAsIs.Any(kept => locations.IsSameOrInside(folder, kept)
                                                             || locations.IsSameOrInside(folder, archivedFolders.MountedAt(kept)?.PhysicalPath ?? kept));
        ClaimsPrincipal user = request.User;
        bool IsUnzippedForIt(string folder) => !IsKeptAsIs(folder) && tree.CanOpen(user, folder)
            && topLevel!.Any(top => tree.IsReachedFrom(user, folder, top)) && passwordLocks.FirstLocked(folder) is null;

        string fileName = name! + options.Extension;
        return (null, () => StartAsync(request, userId, claim, WorkSteps.Downloading,
            job => MakeAsync(job, userId, contents!, topLevel!, IsUnzippedForIt, keptAsIs, fileName, options)));
    }

    /// <summary>
    /// The archived folders in the directory or the selection, for the dialog (see <see cref="ArchivedFolderInDownload"/>). Only those the
    /// user may open; those inside one that is zipped are only known once it is unzipped (they are in its archive).
    /// </summary>
    /// <param name="ofSelection">Those in the user's selection, rather than in the directory of the request.</param>
    public IReadOnlyList<ArchivedFolderInDownload> FoldersIn(EntryRequest request, string userId, bool ofSelection)
    {
        IReadOnlyList<string> topLevel = TopLevelOf(request, userId, ofSelection);
        string from;
        if (!ofSelection)
            from = request.VirtualPath.Trim('/');
        else
        {
            SelectionSnapshot snapshot = selection.Get(userId);
            string[] parents = [.. snapshot.Paths.Select(selected => selected.Contains('/') ? selected[..selected.LastIndexOf('/')] : "")
                .Distinct(StringComparer.OrdinalIgnoreCase)];
            from = parents.Length == 1 ? parents[0] : "";
        }

        List<ArchivedFolderInDownload> folders = [];
        List<string> listed = [];
        foreach (string folder in archivedFolders.ArchivedAtOrBelow(topLevel).Order(StringComparer.OrdinalIgnoreCase))
        {
            string where = archivedFolders.MountedAt(folder)?.PhysicalPath ?? folder;
            // (Not one the download leaves out as it isn't listed: its name would be told)
            if (!tree.CanOpen(request.User, where) || !topLevel.Any(top => tree.IsReachedFrom(request.User, where, top)))
                continue;
            string virtualPath = path.ToVirtualPath(where) is var found && found == "." ? "" : found.Replace('\\', '/');
            string label = from == "" ? virtualPath : virtualPath.Length > from.Length ? virtualPath[(from.Length + 1)..] : locations.NameOf(where);
            string? inside = listed.LastOrDefault(outer => virtualPath.StartsWith(outer + "/", StringComparison.OrdinalIgnoreCase));
            folders.Add(new ArchivedFolderInDownload(virtualPath, label == "" ? locations.NameOf(where) : label,
                archivedFolders.IsZipped(folder), archivedFolders.IsEncrypted(folder), inside));
            listed.Add(virtualPath);
        }
        return folders;
    }

    /// <summary>The kinds of the app's own files that the user would get with the download, for the dialog, and whether that isn't sure.</summary>
    /// <param name="folders">The archived folders in it (<see cref="FoldersIn"/>).</param>
    public (IReadOnlyList<OwnFile> Kinds, bool MayBeMore) OwnFilesIn(EntryRequest request, string userId, bool ofSelection,
        IReadOnlyList<ArchivedFolderInDownload> folders)
    {
        string[] zipped = [.. folders.Where(folder => folder.Zipped).Select(folder => path.ToPhysicalPath(folder.Path)).OfType<string>()];
        return (downloadedOwnFiles.KindsIn(request.User, TopLevelOf(request, userId, ofSelection), zipped), zipped.Length > 0);
    }

    /// <summary>What is downloaded (physical paths): the directory of the request, or what the user selected.</summary>
    private IReadOnlyList<string> TopLevelOf(EntryRequest request, string userId, bool ofSelection)
        => ofSelection ? [.. selection.Get(userId).Paths.Select(path.ToPhysicalPath).OfType<string>()] : [request.PhysicalPath];

    /// <summary>
    /// Starts making it, apart from the request (which may be cut off by a proxy long before a big archive is done), and answers at once
    /// (where the request asks for that) or once it is made.
    /// </summary>
    private async Task<IActionResult> StartAsync(EntryRequest request, string userId, IDisposable claim, IReadOnlyList<string> steps,
        Func<ArchiveJob, Task<ArchiveJobResult>> make)
    {
        // What goes in is only read as the archive gets to it, which may be after this request was answered (respond-async): it reads with the
        // unlocks of this request's browser, as they are then (outside a request, nothing would be unlocked)
        ArchiveJob job;
        try
        {
            Func<Passwords.Protection, bool> unlocks = passwordLocks.UnlocksForLater();
            job = archives.Start(Guid.NewGuid(), userId, claim, steps, async job =>
            {
                using IDisposable carried = passwordLocks.WithUnlocks(unlocks);
                return await make(job);
            }, request.PhysicalPath, Live.LiveConnection.PageOf(request.Request));
        }
        catch
        {
            // It wasn't started, so nothing else gives it back
            claim.Dispose();
            throw;
        }

        // (Before the archive is made, to then ask how far it got: RFC 7240)
        if (Operations.OngoingWork.MayAnswerEarly(request.Request))
            return new ObjectResult(new { id = job.Id }) { StatusCode = StatusCodes.Status202Accepted };

        // (A request that is cut off stops waiting, and the job is then cancelled like one the page left)
        using (job.Waiting())
            return Answer(await job.Finished.WaitAsync(request.Context.RequestAborted));
    }

    /// <summary>
    /// An archived folder's own archive, as it is kept (with the configurations and the history in it), for admins: everything in it goes,
    /// whoever may read it, so it is theirs only. The folder is zipped first if it is unzipped (what counts is then in its copy), and the
    /// archive copied, so that zipping it again later never replaces what is being downloaded.
    /// </summary>
    private async Task<IActionResult> AsIsAsync(EntryRequest request, string userId)
    {
        if (!request.User.IsInRole(AppAccess.AdminRole))
            return new ObjectResult(texts.AsIsAdminsOnly) { StatusCode = StatusCodes.Status403Forbidden };

        string folder = archivedFolders.OuterOf(request.PhysicalPath);
        if (!Directory.Exists(request.PhysicalPath) || archivedFolders.ArchiveStateOf(folder) is null)
            return new BadRequestObjectResult(texts.NotArchived);

        // Unzipped and encrypted, with a password the app doesn't know: asked for now, as it couldn't be zipped
        if (folderPasswords.UnknownPasswordToZipAtOrBelow([request.PhysicalPath]) is { } passwordNeeded)
            return passwordPrompt.Ask(request.Context, passwordNeeded, request.PhysicalPath);

        if (archives.TryClaimMaking(userId) is not { } claim)
            return new ConflictObjectResult(texts.AlreadyPreparing);

        string name = downloads.DownloadNameOf(request.VirtualPath, locations.NameOf(folder));
        return await StartAsync(request, userId, claim, WorkSteps.DownloadingAsIs, job => GuardedAsync(job, async keepTarget =>
        {
            job.Work.Begin(WorkPhases.ZippingKept);
            // (Waits for what uses it, a while at most: the request that asked for this holds no use of it, see ArchiveGate. Opening the
            // folder meanwhile stops it: who opens it needs it now, and this ends as "in use")
            if (!await IsZippedForAsync(job, folder))
                return new ArchiveJobResult(null, false, StatusCodes.Status409Conflict, texts.ArchivedFolderInUse)
                    { FailedAs = Operations.OperationReason.InUse };
            if (ZippedFolders.ArchivedFolders.ArchiveFileOf(folder) is not { } kept)
                return new ArchiveJobResult(null, false, StatusCodes.Status409Conflict, texts.NotArchived);

            string extension = Path.GetExtension(kept);
            string target = keepTarget(archives.NewPath(job.Id, extension));
            Copy(kept, target, job.Work);
            if (job.IsAbandoned)
                throw new OperationCanceledException();
            job.Work.Finish();
            return new ArchiveJobResult(archives.Add(job.Id, userId, target, name + extension), false);
        }));
    }

    /// <summary>
    /// Zips the folder for the download, if it is unzipped; whether it is zipped then. Opening it meanwhile stops that, as who opens it needs
    /// it now.
    /// </summary>
    private async Task<bool> IsZippedForAsync(ArchiveJob job, string folder)
    {
        bool isZipped = await zipper.ZipAsync(folder, stopsWhenOpened: true, context: Operations.OperationContext.For(job.Operation));
        // (Stopped with the download, rather than as it is in use)
        job.Work.ThrowIfCancelled();
        return isZipped;
    }

    /// <summary>
    /// Copies the archive, saying how far it got. Read so that it may be replaced or deleted meanwhile (zipping the folder again renames a new
    /// archive over it), which leaves what is read as it was.
    /// </summary>
    private static void Copy(string source, string target, WorkProgress work)
    {
        using FileStream from = new(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 0);
        using FileStream to = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0);
        work.Begin(WorkPhases.Copying, bytes: from.Length);
        work.Copy(from, to);
    }

    private IActionResult ProgressOf(ClaimsPrincipal user, string userId, Guid id)
    {
        if (archives.FindJob(userId, id) is not { } job)
            return new NotFoundObjectResult(texts.ArchiveGone);

        job.Asked();
        if (!job.Finished.IsCompleted)
            return new JsonResult(new { done = false, status = operations.StatusFor(user, job.Work.Status, tree) });

        ArchiveJobResult result = job.Finished.Result;
        return result.Archive is null
            ? new ObjectResult(result.Failure) { StatusCode = result.FailureStatus }
            : new JsonResult(new { done = true, result.LeftOutUnreadable });
    }

    /// <summary>The answer once it is made: its id, or the refusal it ended with.</summary>
    private static IActionResult Answer(ArchiveJobResult result)
        => result.Archive is null
            ? new ObjectResult(result.Failure) { StatusCode = result.FailureStatus }
            : new JsonResult(new { id = result.Archive.Id, result.LeftOutUnreadable });

    /// <returns>What goes in, the name of the archive and the physical paths at its top level (to measure them), or why nothing does.</returns>
    private (ArchiveContents?, string?, IReadOnlyList<string>?, IActionResult?) OfDirectory(EntryRequest request, ArchiveRequest body)
    {
        if (!Directory.Exists(request.PhysicalPath))
            return (null, null, null, new BadRequestObjectResult(texts.NotADirectory));

        return (ArchiveContents.OfDirectory(request.User, tree, locations, downloadedOwnFiles, OwnFilesToLeaveOut(body), request.PhysicalPath),
            downloads.DownloadNameOf(request.VirtualPath, locations.NameOf(request.PhysicalPath)), [request.PhysicalPath], null);
    }

    private (ArchiveContents?, string?, IReadOnlyList<string>?, IActionResult?) OfSelection(HttpContext context, ClaimsPrincipal user,
        string userId, ArchiveRequest body)
    {
        SelectionSnapshot snapshot = selection.Get(userId);
        if (snapshot.Busy)
            return (null, null, null, new ConflictObjectResult(texts.SelectionBusy));
        if (snapshot.Version != body.Version)
            return (null, null, null, new ConflictObjectResult(texts.SelectionChanged));
        if (snapshot.Paths.Count == 0)
            return (null, null, null, new BadRequestObjectResult(texts.NothingSelected));

        // Each selected entry must still be there and openable. One that the user may no longer know of isn't named.
        IReadOnlyList<FileSystemInfo?> found = path.FindEntries(snapshot.Paths);
        List<FileSystemInfo> entries = [];
        foreach (FileSystemInfo? entry in found)
        {
            if (entry is null || !tree.IsKnown(user, entry))
                return (null, null, null, new ConflictObjectResult(texts.SelectedEntryGone));
            // One a password locks for this browser (it can be selected): its password is asked for, and the request sent again
            if (passwordLocks.FirstLocked(entry.FullName) is { } locked)
                return (null, null, null, passwordPrompt.Ask(context, locked, entry.FullName));
            if (!tree.CanOpen(user, entry))
                return (null, null, null, new ObjectResult(texts.NoReadAccess(tree.Display(entry.FullName)))
                    { StatusCode = StatusCodes.Status403Forbidden });
            entries.Add(entry);
        }

        // Named after the directory they are in, where they are all in the same one
        string[] parents = [.. snapshot.Paths.Select(selected => selected.Contains('/') ? selected[..selected.LastIndexOf('/')] : "")
            .Distinct(StringComparer.OrdinalIgnoreCase)];
        string parentPath = parents.Length == 1 ? parents[0] : "";
        string parentName = parentPath == "" ? "" : parentPath[(parentPath.LastIndexOf('/') + 1)..];
        return (ArchiveContents.OfEntries(user, tree, locations, downloadedOwnFiles, OwnFilesToLeaveOut(body), entries), downloads.DownloadNameOf(parentPath, parentName),
            [.. entries.Select(entry => entry.FullName)], null);
    }

    private static IReadOnlyCollection<OwnFile> OwnFilesToLeaveOut(ArchiveRequest body)
        => [.. (body.LeaveOut ?? []).Select(OwnFile.Of).OfType<OwnFile>()];

    /// <param name="isUnzippedForIt">Whether that archived folder is unzipped, for what is in it to go in.</param>
    private Task<ArchiveJobResult> MakeAsync(ArchiveJob job, string userId, ArchiveContents contents, IReadOnlyList<string> topLevel,
        Func<string, bool> isUnzippedForIt, IReadOnlyList<string> keptAsIs, string fileName, ArchiveOptions options)
        => GuardedAsync(job, async keepTarget =>
        {
            job.Work.Begin(WorkPhases.UnzippingInside);
            try
            {
                await unzipper.UnzipAllAtOrBelowAsync(topLevel, isUnzippedForIt, job.Operation);
            }
            catch (IOException e)
            {
                logger.LogError(e, "An archived folder in the download {id} could not be unzipped", job.Id);
                return new ArchiveJobResult(null, false, StatusCodes.Status500InternalServerError, texts.ArchivedFolderUnzipFailed)
                    { FailedAs = Operations.OperationEnd.ReasonOf(e) };
            }

            // What goes in as it is kept is its archive: zipped first, where it is unzipped (opening it meanwhile stops that, as for the
            // as-is download of the folder itself)
            job.Work.Begin(WorkPhases.ZippingKept);
            foreach (string folder in keptAsIs)
                if (!await IsZippedForAsync(job, folder))
                    return new ArchiveJobResult(null, false, StatusCodes.Status409Conflict, texts.ArchivedFolderInUse)
                        { FailedAs = Operations.OperationReason.InUse };

            string target = keepTarget(archives.NewPath(job.Id, options.Extension));
            // The archived folders it reads stay unzipped until it is done (the request that asked for it may be answered long before)
            using IDisposable uses = await folderUses.UseAllAroundAsync(topLevel, job.Work);
            using (await archives.WaitForTurnAsync(job))
            {
                job.Work.Begin(WorkPhases.Measuring);
                (long bytes, int files) = ArchiveSize.Measure(locations, topLevel, job.Work.Token);
                job.Work.Begin(WorkPhases.Writing, files, bytes, options.Password is null ? null : WorkPhases.Encrypting);
                await ArchiveWriter.WriteAsync(contents.Folder, options, target, job.Work);
            }

            // (The progress only says so when it moves: the last of it may have been read after the page was left)
            if (job.IsAbandoned)
                throw new OperationCanceledException();

            // Checked again at the end, as the permissions may have changed while it was written
            if (!contents.StillReadable())
            {
                DeleteQuietly(target);
                return new ArchiveJobResult(null, false, StatusCodes.Status409Conflict, texts.PermissionsChanged);
            }

            job.Work.Finish();
            return new ArchiveJobResult(archives.Add(job.Id, userId, target, fileName), contents.LeftOutUnreadable);
        });

    /// <summary>
    /// Runs the making of an archive, and turns what goes wrong into its refusal, deleting what was written (the file that
    /// <paramref name="work"/> says it writes to, through the function it is given).
    /// </summary>
    private async Task<ArchiveJobResult> GuardedAsync(ArchiveJob job, Func<Func<string, string>, Task<ArchiveJobResult>> work)
    {
        string? target = null;
        try
        {
            return await work(path => target = path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not make the archive {id} at {path}", job.Id, target);
            DeleteQuietly(target);
            return new ArchiveJobResult(null, false, StatusCodes.Status500InternalServerError, texts.ServerCantRead)
                { FailedAs = Operations.OperationEnd.ReasonOf(e) };
        }
        catch (OperationCanceledException)
        {
            // Cancelled, or the page was left (nobody asked for it a while), or the app stops: nothing is kept of it
            DeleteQuietly(target);
            return job.Operation?.IsCancelled == true
                ? new ArchiveJobResult(null, false, StatusCodes.Status409Conflict, texts.Cancelled)
                : new ArchiveJobResult(null, false, StatusCodes.Status410Gone, texts.ArchiveGone);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Making the archive {id} at {path} failed", job.Id, target);
            DeleteQuietly(target);
            return new ArchiveJobResult(null, false, StatusCodes.Status500InternalServerError, texts.ServerCantRead)
                { FailedAs = Operations.OperationReason.Unknown };
        }
    }

    /// <summary>The body as JSON, read up to <see cref="MaxBodyBytes"/>; null if it is none such.</summary>
    private static async Task<ArchiveRequest?> ReadBodyAsync(HttpContext context)
    {
        // ReadFromJsonAsync throws something other than a JsonException for a body that isn't sent as JSON
        if (!context.Request.HasJsonContentType())
            return null;

        if (await TextFiles.ReadAtMostAsync(context.Request.Body, MaxBodyBytes) is not { } bytes)
            return null;

        try
        {
            return JsonSerializer.Deserialize<ArchiveRequest>(bytes, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>As ASP.NET reads JSON: names in camelCase.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static void DeleteQuietly(string? path)
    {
        if (path is null)
            return;
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left to PreparedArchives.DeleteStale
        }
    }
}
