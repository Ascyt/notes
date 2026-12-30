using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Addresses;
using Notes.Features.Auth;
using Notes.Features.Components.OwnFileChoices;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.Upload;

/// <summary>
/// Answers <c>?upload</c>: <c>?upload=start</c> returns an id made by the server, then the file follows as a sequence of raw chunks
/// (<c>?upload=&lt;id&gt;&amp;name=..&amp;offset=..&amp;last=..</c>) so that neither memory nor the request size limits of the server
/// or proxies cap the file size. <c>&amp;folder=a/b</c> puts the file into those folders inside the directory, which are made if they aren't
/// there. <c>?upload=&lt;id&gt;&amp;state</c> tells how far one got (after a request that was cut off), <c>?upload=&lt;id&gt;&amp;abort</c> discards it.
/// <para>
/// A part is answered with 200, the last one with the path the file got. If that isn't in place yet, or parts are missing, the answer is 202,
/// with <c>{ "received": n, "placing": true }</c>.
/// </para>
/// <para>
/// A .zip or .7z can be unzipped once it is uploaded: <c>&amp;unzip</c> (with every chunk, so that it is checked early whether the folder
/// may be made) puts it in place as a file that is to be unzipped into a new folder named after it, in the background
/// (<see cref="UploadedArchiveUnzipper"/>), which the listing shows. <c>&amp;settings=</c> names which of the app's own files in it come in
/// (<see cref="IncomingOwnFiles"/>); <c>?upload=settings</c> tells which there are, from the index of an archive that isn't uploaded yet
/// (<see cref="ArchiveIndexes"/>).
/// </para>
/// </summary>
public sealed class UploadHandler(IPathService path, IUploadService uploadService, AccessTree tree, LimitsConfig limits, HistoryService history,
    AppAddresses appAddresses, UploadTexts texts, EntryTexts entryTexts, NameTexts nameTexts, Configuration.FolderConfigStore configs,
    UploadedArchiveUnzipper unzipper, UnzipChoices unzipChoices, IncomingOwnFiles incomingOwnFiles, OwnFileTexts ownFileTexts,
    Preferences.Resolution.EntryOptions entryOptions, Passwords.PasswordLocks passwordLocks)
    : IEntryPostAction
{
    public const string UploadParameter = "upload";
    public const string FolderParameter = "folder";

    public string Parameter => UploadParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest entryRequest)
    {
        (HttpRequest request, ClaimsPrincipal user, string physicalPath, string upload) = (entryRequest.Request, entryRequest.User,
            entryRequest.PhysicalPath, entryRequest.Value);
        if (!Directory.Exists(physicalPath))
            return new NotFoundObjectResult(entryTexts.DirectoryNotFound);
        // Uploading into a directory the user may not read would tell them which names are taken in it
        if (!tree.GetAccess(user, physicalPath).CanRead)
            return Forbidden(entryTexts.NoReadAccessToDirectory);

        // The user's own folder holds their uploads, so the id means nothing to anyone else
        string? userId = user.FindFirst("sub")?.Value;
        // (Not a Forbid: the cookie scheme would answer it with a redirect to a page that doesn't exist)
        if (userId is null)
            return Forbidden(texts.LoginRequired);
        if (upload == SettingsParameter)
            return await OwnFilesInAsync(request);

        // The folders inside the directory the file goes into (&folder=a/b), made if they aren't there. Each is a name of a new entry.
        List<string> folders = [];
        foreach (string folder in request.Query[FolderParameter].ToString().Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (NewNames.Check(folder, out string normalizedFolder) is { } invalidFolder)
                return new BadRequestObjectResult(nameTexts.Problem(invalidFolder));
            folders.Add(normalizedFolder);
        }
        string targetDirectory = uploadService.TargetDirectory(physicalPath, folders);

        try
        {
            if (upload == "start")
                return new ContentResult { Content = uploadService.StartUpload(userId, targetDirectory) };
            if (!Guid.TryParse(upload, out Guid uploadId))
                return new BadRequestObjectResult(entryTexts.InvalidRequest);
            if (request.Query["abort"].Count > 0)
            {
                await uploadService.AbortUploadAsync(userId, uploadId);
                return new OkResult();
            }
            if (request.Query["state"].Count > 0)
            {
                UploadStanding standing = await uploadService.GetStandingAsync(userId, uploadId);
                return standing.Stage == UploadStage.Gone
                    ? new ObjectResult(texts.NoSuchUpload) { StatusCode = StatusCodes.Status410Gone }
                    : AnswerOf(standing);
            }
            return await ReceivePartAsync(entryRequest, userId, uploadId, targetDirectory, folders);
        }
        catch (AccessDeniedException e)
        {
            return Forbidden(e.Message);
        }
        catch (UploadRefusedException e)
        {
            return new ObjectResult(e.Message) { StatusCode = e.StatusCode };
        }
    }

    private async Task<IActionResult> ReceivePartAsync(EntryRequest entryRequest, string userId, Guid uploadId, string targetDirectory,
        List<string> folders)
    {
        (HttpRequest request, ClaimsPrincipal user, string physicalPath) = (entryRequest.Request, entryRequest.User, entryRequest.PhysicalPath);
        if (NewNames.Check(request.Query["name"].ToString(), out string name) is { } invalid)
            return new BadRequestObjectResult(nameTexts.Problem(invalid));
        // (Only an archive is unzipped: for any other file it means nothing)
        bool unzip = request.Query.ContainsKey(UnzipParameter) && UploadedArchives.FormatOf(name) is not null;
        if (!long.TryParse(request.Query["offset"], out long offset) || offset < 0)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        long? fileSize = null;
        if (request.Query["size"].Count > 0)
        {
            if (!long.TryParse(request.Query["size"], out long size) || size < 0)
                return new BadRequestObjectResult(entryTexts.InvalidRequest);
            fileSize = size;
        }

        // Asked early (with every chunk) so that a file that can't be put here isn't uploaded in vain, and once more for the name the
        // finished file actually gets, under the lock (the directory may have changed since this chunk was checked). What is made needs its
        // directory to be readable, as for anything created; a folder that is there is only gone into if it may be read.
        bool MayCreate(string physical) => tree.GetAccess(user, Path.GetDirectoryName(physical)!).CanRead && tree.GetAccess(user, physical).CanCreate;
        bool MayEnter(string physical) => tree.GetAccess(user, physical).CanRead;
        if (!MayCreate(Path.Combine(targetDirectory, name)) || (!Directory.Exists(targetDirectory) && !MayCreate(targetDirectory)))
            return Forbidden(texts.CantCreate(name));
        string newVirtualPath = path.ToVirtualPath(Path.Combine(targetDirectory, name));
        if (limits.IsTooLong(newVirtualPath))
            return new BadRequestObjectResult(nameTexts.PathTooLong(newVirtualPath, limits.MaxPathBytes));
        // (At the root, where the pages of the app may be. The name the file gets if this one is taken, "name (1)", is no address of the app.)
        string firstNewVirtualPath = path.ToVirtualPath(Path.Combine(physicalPath, folders.FirstOrDefault() ?? name));
        if (appAddresses.TakesNewEntry(firstNewVirtualPath))
            return new BadRequestObjectResult(nameTexts.TakenByTheApp(folders.FirstOrDefault() ?? name));
        // Nor a short name of a redirect: of the directory it is uploaded into, and of the folder the file goes into (where that is there)
        if (entryOptions.IsShortNameIn(user, physicalPath, folders.FirstOrDefault() ?? name))
            return new BadRequestObjectResult(nameTexts.TakenByRedirect(folders.FirstOrDefault() ?? name));
        if (folders.Count > 0 && Directory.Exists(targetDirectory) && entryOptions.IsShortNameIn(user, targetDirectory, name))
            return new BadRequestObjectResult(nameTexts.TakenByRedirect(name));
        // The folder it is unzipped into, by the name it gets if that is free (the number it may get instead is not asked about)
        string unzippedFolder = UploadedArchiveUnzipper.FolderNameOf(name);
        if (unzip && !MayCreate(Path.Combine(targetDirectory, unzippedFolder)))
            return Forbidden(texts.CantCreateFolder(name, unzippedFolder));
        if (!TryReadChosen(request, unzip, out List<OwnFile>? chosen))
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        foreach (OwnFile file in chosen ?? [])
            if (incomingOwnFiles.WhyNot(user, Path.Combine(targetDirectory, unzippedFolder), file) is { } why)
                return Forbidden(ownFileTexts.MayNotComeIn(why, file.Name));

        bool isLast = request.Query["last"].Count > 0;
        // (Putting it in place may go on after this request, with what its browser has unlocked)
        Func<Passwords.Protection, bool> unlocks = isLast ? passwordLocks.UnlocksForLater() : _ => false;
        UploadStanding standing = await uploadService.ReceivePartAsync(userId, uploadId,
            new UploadTarget(physicalPath, folders, name, MayCreate, MayEnter)
            {
                UnzipAfterwards = unzip,
                BeforeUnzipping = archive => unzipChoices.Keep(archive, new UnzipChoice(chosen, user, unlocks)),
                CarryRequest = () => passwordLocks.WithUnlocks(unlocks),
                WhenPlaced = finished => WhenPlaced(finished, user, unzip)
            },
            new UploadPart(offset, isLast, request.Body, fileSize));
        return standing switch
        {
            { Stage: UploadStage.Gone } => new ConflictObjectResult(texts.NoSuchUpload),
            { Stage: UploadStage.Receiving } when !isLast => new ContentResult { Content = "" },
            _ => AnswerOf(standing)
        };
    }

    /// <summary>
    /// Which of the app's own files are to come in, where that was chosen (null otherwise). False if a name is none of them.
    /// </summary>
    private static bool TryReadChosen(HttpRequest request, bool unzip, out List<OwnFile>? chosen)
    {
        chosen = null;
        if (!unzip || !request.Query.ContainsKey(SettingsParameter))
            return true;
        OwnFile?[] named = [.. request.Query[SettingsParameter].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Select(OwnFile.Of)];
        chosen = [.. named.OfType<OwnFile>().Distinct()];
        return !named.Contains(null);
    }

    /// <summary>
    /// Which of the app's own files are in an archive, by its first bytes and its end (<see cref="ArchiveIndexes"/>), or where that would have
    /// to begin: <c>{ "ownFiles": [ … ] }</c> or <c>{ "from": 1234 }</c>.
    /// </summary>
    private async Task<IActionResult> OwnFilesInAsync(HttpRequest request)
    {
        if (UploadedArchives.FormatOf(request.Query["name"].ToString()) is not { } format
            || !long.TryParse(request.Query["size"], out long size) || size < 0
            || !long.TryParse(request.Query["from"], out long from) || from < 0 || from > size)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        int head = (int)Math.Min(ArchiveIndexes.HeadBytes, size);
        if (size - from > ArchiveIndexes.MaxBytes)
            return new ObjectResult(entryTexts.InvalidRequest) { StatusCode = StatusCodes.Status413PayloadTooLarge };
        if (await Editor.TextFiles.ReadAtMostAsync(request.Body, ArchiveIndexes.MaxBytes + ArchiveIndexes.HeadBytes) is not { } sent
            || sent.Length != head + (size - from))
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        ArchiveLook look = ArchiveIndexes.Read(format, sent.AsMemory(0, head), sent.AsMemory(head), from, size);
        return new JsonResult(look.From is { } needed ? new { from = needed } : new { ownFiles = look.OwnFiles.Select(file => file.Name) });
    }

    /// <summary>The file has its place now, and an entry in the configuration of its directory.</summary>
    private void WhenPlaced(string finished, ClaimsPrincipal user, bool unzip)
    {
        string directory = Path.GetDirectoryName(finished)!;
        history.AfterChange(user, [finished, .. configs.SettingsPathsOf(directory)], HistoryChangeKind.Change);
        if (unzip && configs.Get(directory).Config?.FindFile(Path.GetFileName(finished))?.UnzipPending == true)
            unzipper.Start(finished, user);
    }

    /// <summary>The path of a finished one, or how far it got.</summary>
    private static IActionResult AnswerOf(UploadStanding standing)
        => standing.Stage == UploadStage.Finished
            ? new ContentResult { Content = standing.VirtualPath }
            : new JsonResult(new { received = standing.Received, placing = standing.Stage == UploadStage.Placing })
                { StatusCode = StatusCodes.Status202Accepted };

    private static ObjectResult Forbidden(string message)
        => new(message) { StatusCode = StatusCodes.Status403Forbidden };

    public const string UnzipParameter = "unzip";
    public const string SettingsParameter = "settings";
}
