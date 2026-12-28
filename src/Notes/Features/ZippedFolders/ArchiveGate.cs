using Microsoft.AspNetCore.Mvc;
using Notes.Extensions;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Features.ZippedFolders;

/// <summary>What <see cref="ArchiveGate.EnterAsync"/> decided: go on (the folders along the path are unzipped), or answer with this.</summary>
/// <param name="Result">The answer instead, or null to go on.</param>
/// <param name="Page">For a page: what it shows while the folder is unzipped (with <see cref="Result"/> null).</param>
/// <param name="LoginNeeded">For a page of someone who isn't logged in: what it shows instead of unzipping (with <see cref="Result"/> null).</param>
/// <param name="WhileSwitchedOff">For a page: that storage operations are switched off (with <see cref="Result"/> null).</param>
/// <param name="Problems">For a page: why the folder can't be opened (with <see cref="Result"/> null).</param>
public sealed record ArchiveGateAnswer(IActionResult? Result, _Unzipping? Page, _ZippedNeedsLogin? LoginNeeded = null,
    _FolderProblems? Problems = null, _ZippedWhileSwitchedOff? WhileSwitchedOff = null)
{
    public static ArchiveGateAnswer GoOn { get; } = new(null, null);
}

/// <summary>
/// In front of every request of an entry (<see cref="Pages.IndexModel"/>): an archived folder along its path that is zipped is unzipped
/// first (<see cref="ArchivedFolders"/>), and every unzipped one along it is held in use until the request is answered, so that it is not
/// zipped under it. What takes longer than <see cref="ArchivesConfig.WaitSeconds"/> is answered instead:
/// <list type="bullet">
/// <item>a page, with the page that shows how far it got (<see cref="_Unzipping"/>);</item>
/// <item>anything else with 503, <see cref="UnzippingHeader"/> (the address of the folder) and <c>Retry-After</c>: the page's scripts wait
/// and send it again (<c>_Unzipping.ts</c>), a program asks again later;</item>
/// <item><c>GET &lt;folder&gt;?unzip</c> with how far it got: <c>{ "done": bool, "progress": 0…1 }</c>.</item>
/// </list>
/// Only who may open the folder (and has its password, where it has one) gets it unzipped. For everyone else the request goes on as if it
/// were zipped: what is in it isn't found, which is answered as for anything that isn't there (or with the password prompt). Someone who
/// isn't logged in starts no work, so they don't get it unzipped either, though they may open it: they are told to log in (the page
/// <see cref="_ZippedNeedsLogin"/>, anything else 401). One that is unzipped already they may read. One whose archive can't be opened (damaged,
/// or encrypted with another password) is answered with what is wrong: the page <see cref="_FolderProblems"/>, anything else 409. So is any that
/// is zipped while storage operations are switched off (<see cref="_ZippedWhileSwitchedOff"/>).
/// </summary>
public sealed class ArchiveGate(FolderUses folderUses, FolderProblemFinder problemFinder, FolderUnzipper unzipper, AccessTree tree,
    PasswordLocks passwordLocks, PasswordUnlocks unlocks, Configuration.FolderConfigStore configs, IPathService paths,
    ArchivesConfig settings, UnzipTexts texts, Operations.StorageOperations operations, ProblemPages problemPages,
    ProblemTexts problemTexts, ArchivedFolders archives)
{
    public const string UnzipParameter = "unzip";
    public const string UnzippingHeader = "X-Notes-Unzipping";
    private const string RenameParameter = "rename";

    /// <summary>
    /// The actions that work on an archived folder as a whole (its configuration and permissions, its place in the selection, its password), for
    /// which it isn't unzipped when it is the entry of the request. Anything else (listing it, downloading what is in it, putting something
    /// into it) needs what is in it.
    /// </summary>
    private static readonly string[] WholeFolderParameters = ["config", "perms", "selection", "unlock", "lock"];

    /// <summary>
    /// <c>?archive</c> needs what is in the entry only to make an archive of the directory or of the selection (which may be in it): asking
    /// how far an archive got, downloading it, or downloading the folder's own archive as it is (which zips it) works on it as a whole.
    /// </summary>
    private const string ArchiveParameter = "archive";
    private static readonly string[] ArchivesOfContents = ["directory", "selection"];

    /// <param name="isPage">Whether a page is asked for (a GET without an action), which shows how far it got while it waits.</param>
    public async Task<ArchiveGateAnswer> EnterAsync(HttpContext context, string virtualPath, bool isPage)
    {
        HttpRequest request = context.Request;
        // Zipping what is unzipped (ZipHandler) holds no use of anything, which would keep it from being zipped, and unzips nothing
        if (HttpMethods.IsPost(request.Method) && request.Query.ContainsKey(ZipHandler.ZipParameter))
            return ArchiveGateAnswer.GoOn;
        // Neither does asking how far zipping got (ZippingHandler): a use, or unzipping, would stop the zipping it asks about
        if (HttpMethods.IsGet(request.Method) && request.Query.ContainsKey(ZippingHandler.ZippingParameter))
            return ArchiveGateAnswer.GoOn;

        // An upload goes into folders inside the entry, too (those that aren't there yet are no archived ones)
        if (HttpMethods.IsPost(request.Method) && request.Query.ContainsKey(Components.Upload.UploadHandler.UploadParameter)
            && request.Query.TryGetValue(Components.Upload.UploadHandler.FolderParameter, out var folder))
            virtualPath += "/" + folder;

        bool asksProgress = HttpMethods.IsGet(request.Method) && request.Query.ContainsKey(UnzipParameter);
        bool worksOnWholeFolder = HttpMethods.IsDelete(request.Method)
            // (A rename reads what it has to know of what is in it from its archive, as a delete does)
            || (HttpMethods.IsPost(request.Method) && request.Query.ContainsKey(RenameParameter))
            || WholeFolderParameters.Any(parameter => request.Query.ContainsKey(parameter))
            || (request.Query.ContainsKey(ProblemHandler.ProblemParameter) && !ProblemHandler.NeedsContents(request))
            || (request.Query.TryGetValue(ArchiveParameter, out var archive) && !ArchivesOfContents.Contains(archive.ToString()));
        bool includingTarget = asksProgress || !worksOnWholeFolder;

        // (Real time: this is how long a person waits, not something the app's clock decides)
        Task waited = Task.Delay(TimeSpan.FromSeconds(settings.WaitSeconds));

        for (;;)
        {
            (string? zipped, IDisposable uses) = await folderUses.EnterAsync(virtualPath, includingTarget);
            if (zipped is null)
            {
                // Held until the answer is sent (a download is read while it is)
                context.Response.RegisterForDispose(uses);
                return asksProgress ? new ArchiveGateAnswer(new JsonResult(new { done = true }), null) : ArchiveGateAnswer.GoOn;
            }
            uses.Dispose();
            // Pointing at a reference unzips nothing: what is in there has no card for now
            if (HttpMethods.IsGet(request.Method) && request.Query.ContainsKey(Markdown.Cards.ReferenceCardHandler.CardParameter))
                return ArchiveGateAnswer.GoOn;

            // Not to be unzipped by whoever may not see what is in it: for them it stays as it is (and the password is asked for first)
            if (!tree.CanOpen(context.User, zipped) || passwordLocks.FirstLocked(zipped) is not null)
                return ArchiveGateAnswer.GoOn;

            string display = paths.ToVirtualPath(zipped) is var shown and not "." ? shown : "";
            // Unzipping is work, which only someone logged in starts (they may still read what is unzipped already)
            if (context.User.Identity?.IsAuthenticated != true)
                return isPage
                    ? new ArchiveGateAnswer(null, null, new _ZippedNeedsLogin { Display = display, ReturnUrl = context.OriginalPathAndQuery })
                    : new ArchiveGateAnswer(new ObjectResult(texts.LoginRequired.Replace("{entry}", display))
                        { StatusCode = StatusCodes.Status401Unauthorized }, null);

            if (operations.WhyNoneMayBegin is { } switchedOff)
                return WhileSwitchedOff(switchedOff);

            // (Known not to open, and its archive and password are still the same: it isn't tried over and over, which its page would wait for)
            if (problemFinder.LookForProblems(zipped).FirstOrDefault(problem => problem.KeepsItClosed) is { } known)
                return Closed(known);

            UnzipJob job = unzipper.Unzip(zipped);
            if (await Task.WhenAny(job.Finished, waited) == job.Finished)
            {
                // Encrypted, and its password isn't known (the app restarted, say) though the browser has it unlocked: asked for it again,
                // which tells the app the password (ArchivePasswords). The request goes on as for a zipped folder, to the password prompt.
                if (job.NeedsPasswordOf is { } passwordFolder && configs.Get(passwordFolder).Config?.PasswordHash is { } hash)
                {
                    unlocks.Lock(context, new Protection(passwordFolder, hash));
                    return ArchiveGateAnswer.GoOn;
                }
                // (Its archiving is turned off, and its archive can't be opened: an ordinary one that needs attention, which its page shows)
                if (await job.Finished is not null && !archives.IsZipped(zipped))
                    continue;
                if (await job.Finished is not null
                    && problemFinder.ProblemsOf(zipped).FirstOrDefault(problem => problem.KeepsItClosed) is { } found)
                    return Closed(found);
                // (Stopped as they were switched off meanwhile)
                if (await job.Finished is not null && operations.WhyNoneMayBegin is { } switchedOffMeanwhile)
                    return WhileSwitchedOff(switchedOffMeanwhile);
                if (await job.Finished is not null)
                    return new ArchiveGateAnswer(new ObjectResult(texts.Failed) { StatusCode = StatusCodes.Status500InternalServerError }, null);
                // Unzipped: looked at again (an archived folder inside it may be next)
                continue;
            }

            string address = VirtualPaths.ToAddress(paths.ToVirtualPath(zipped));
            WorkStatus status = operations.StatusFor(context.User, job.Work.Status, tree);
            // (With the operation it is, by which the page finds it in the list of those running, and cancels it)
            if (asksProgress)
                return new ArchiveGateAnswer(new JsonResult(new { done = false, status, operation = job.Work.OperationId }), null);
            if (isPage)
                return new ArchiveGateAnswer(null, new _Unzipping { Address = address, Display = display, Status = status });

            context.Response.Headers[UnzippingHeader] = address;
            context.Response.Headers.RetryAfter = "2";
            return new ArchiveGateAnswer(new ObjectResult(texts.Unzipping.Replace("{entry}", display))
                { StatusCode = StatusCodes.Status503ServiceUnavailable }, null);

            ArchiveGateAnswer WhileSwitchedOff(string why)
                => isPage
                    ? new ArchiveGateAnswer(null, null, WhileSwitchedOff: new _ZippedWhileSwitchedOff { Display = display })
                    : new ArchiveGateAnswer(new ConflictObjectResult(why), null);

            ArchiveGateAnswer Closed(FolderProblem problem)
                => isPage && problemPages.Of(context.User, zipped, looksAgain: false) is { } problems
                    ? new ArchiveGateAnswer(null, null, Problems: problems)
                    : new ArchiveGateAnswer(new ConflictObjectResult(problemTexts.CantBeOpened("/" + display, problem.Kind)), null);
        }
    }
}
