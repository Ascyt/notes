using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Components.SelectedRedirects;
using Notes.Features.Components.Selection;
using Notes.Features.EntryActions;

namespace Notes.Features.Components.Transfer;

/// <summary>Body of a transfer request: the version of the selection the page showed when the user clicked.</summary>
public sealed record TransferRequest(long Version);

/// <summary>
/// Answers <c>POST ?transfer=copy</c> and <c>?transfer=move</c>: puts the user's selection into the directory the request is for.
/// <c>?transfer=delete</c> deletes the selection instead (the directory plays no part).
/// Answers when it is all done; the selection is cleared after a success and kept after a failure. A success answers
/// <c>{ "leftOutUnreadable": bool }</c>: whether a copy left out entries the user may not read. What takes longer goes on after the answer where
/// the page asks for that (<see cref="Operations.OngoingWork"/>): 202 with <c>{ "operation": id }</c>, and the selection is let go of.
/// </summary>
public sealed class TransferHandler(ISelectionService selection, ITransferService transfer, TransferTexts texts, EntryTexts entryTexts,
    ZippedFolders.ArchivePasswordPrompt passwordPrompt, Passwords.PasswordLocks passwordLocks, Passwords.PasswordGate passwordGate,
    Helpers.IPathService path, Operations.OngoingWork ongoingWork, RedirectTransfer redirectTransfer) : IEntryPostAction
{
    public const string TransferParameter = "transfer";

    /// <summary>Who has the selected redirects in the new directory: <c>everyone</c> or <c>me</c>.</summary>
    private const string RedirectsParameter = "redirects";

    public string Parameter => TransferParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest entryRequest)
    {
        (HttpRequest request, ClaimsPrincipal user, string physicalDirectory, string kindName) = (entryRequest.Request, entryRequest.User,
            entryRequest.PhysicalPath, entryRequest.Value);
        TransferKind kind;
        switch (kindName)
        {
            case "copy":
                kind = TransferKind.Copy;
                break;
            case "move":
                kind = TransferKind.Move;
                break;
            case "delete":
                kind = TransferKind.Delete;
                break;
            default:
                return new BadRequestObjectResult(entryTexts.InvalidRequest);
        }

        if (!Directory.Exists(physicalDirectory))
            return new NotFoundObjectResult(entryTexts.DirectoryNotFound);

        // Without an id there is no selection (and the cookie scheme would answer a Forbid with a redirect to a page that doesn't exist)
        string? userId = SelectionHandler.UserIdOf(user);
        if (userId is null)
            return new ObjectResult(texts.LoginRequired) { StatusCode = StatusCodes.Status403Forbidden };

        // ReadFromJsonAsync throws something other than a JsonException for a body that isn't sent as JSON
        if (!request.HasJsonContentType())
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        TransferRequest? body;
        try
        {
            body = await request.ReadFromJsonAsync<TransferRequest>();
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        }

        if (body is null)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        // What a password locks for this browser can't be copied, moved or deleted (the transfer would refuse it as unreadable): its password is
        // asked for first, and the request sent again. Before the selection is taken, whose version a request sent again still has to match.
        SelectionSnapshot asked = selection.Get(userId);
        foreach (string selected in asked.Paths.Concat(asked.Redirects.Select(redirect => redirect.Directory).Distinct()))
            if (path.ToPhysicalPath(selected) is { } physical && passwordLocks.FirstLocked(physical) is { } locked)
                return passwordGate.Refusal(request.HttpContext, locked, physical);

        string redirectsFor = request.Query[RedirectsParameter].ToString();
        if (redirectsFor is not ("everyone" or "me") && (request.Query.ContainsKey(RedirectsParameter) || (asked.Redirects.Count > 0 && kind != TransferKind.Delete)))
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        // Takes the selection (so that no other tab can change it or transfer it as well) only if it is the one the page showed
        TransferBegin begin = selection.TryBeginTransfer(userId, body.Version);
        switch (begin.Outcome)
        {
            case TransferBeginOutcome.Busy:
                return new ConflictObjectResult(texts.AlreadyInProgress);
            case TransferBeginOutcome.Changed:
                return new ConflictObjectResult(texts.SelectionChanged);
            case TransferBeginOutcome.Empty:
                return new BadRequestObjectResult(texts.NothingSelected);
        }

        RedirectsToTransfer redirects = new(begin.Redirects, ForEveryone: redirectsFor == "everyone");
        if (begin.Paths.Count == 0)
            return await TransferRedirectsAsync(request.HttpContext, user, userId, kind, physicalDirectory, redirects);

        // (Not to be asked of the request once that is answered)
        HttpContext context = request.HttpContext;
        Guid? operationId = Operations.StorageOperations.IdNamedBy(request);
        SelectedItems letGoOf = SelectedItems.None;
        return await ongoingWork.RunAsync(request, user, async going =>
        {
            TransferResult result = new(StatusCodes.Status500InternalServerError, texts.FailedUnexpectedly);
            try
            {
                using IDisposable unlocks = passwordLocks.CarryBeyondRequest(() => going.IsAnswered)();
                result = await transfer.RunAsync(user, kind, physicalDirectory, begin.Paths, (work, operation) =>
                {
                    selection.ShowProgress(userId, work);
                    going.MayBeAnswered(operation, () =>
                    {
                        // Something else can be selected (and transferred) while this goes on
                        letGoOf = selection.LetGo(userId);
                        return new ObjectResult(new { operation = operation.Id }) { StatusCode = StatusCodes.Status202Accepted };
                    });
                }, operationId, redirects);
            }
            finally
            {
                if (!await going.EndAsync())
                    selection.EndTransfer(userId, clear: result.IsSuccess);
                else if (!result.IsSuccess)
                    selection.PutBack(userId, letGoOf);
            }
            // (Nobody gets the answer any more: how it ended was told by the operation)
            return going.IsAnswered ? new EmptyResult() : Answer(context, result, physicalDirectory);
        });
    }

    private async Task<IActionResult> TransferRedirectsAsync(HttpContext context, ClaimsPrincipal user, string userId, TransferKind kind,
        string physicalDirectory, RedirectsToTransfer redirects)
    {
        bool isDone = false;
        try
        {
            TransferResult result = await redirectTransfer.RunAloneAsync(user, kind, physicalDirectory, redirects);
            isDone = result.IsSuccess;
            return Answer(context, result, physicalDirectory);
        }
        finally
        {
            selection.EndTransfer(userId, clear: isDone);
        }
    }

    private IActionResult Answer(HttpContext context, TransferResult result, string physicalDirectory)
    {
        if (result.PasswordNeeded is { } passwordNeeded)
            return passwordPrompt.Ask(context, passwordNeeded, physicalDirectory);
        return result.IsSuccess
            ? new JsonResult(new { result.LeftOutUnreadable })
            : new ObjectResult(result.Message) { StatusCode = result.StatusCode };
    }
}
