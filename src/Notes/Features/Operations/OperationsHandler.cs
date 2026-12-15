using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.EntryActions;

namespace Notes.Features.Operations;

/// <summary>Body of a cancel: the id of the operation.</summary>
public sealed record CancelOperationRequest(Guid Id);

/// <summary>
/// <c>POST /?operations=cancel</c> with <c>{ "id": … }</c> cancels a storage operation that runs, if the user may (who started it, and admins):
/// the button of a row of the list that the page is told (<see cref="OperationsLiveUpdates"/>). Asked of any entry; nobody who isn't logged in
/// has any (404).
/// </summary>
public sealed class OperationsHandler(StorageOperations operations, AccessTree tree, OperationTexts texts, EntryTexts entryTexts)
    : IEntryPostAction
{
    public const string OperationsParameter = "operations";
    public const string CancelValue = "cancel";

    public string Parameter => OperationsParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    /// <summary>Cancelling says no more than where something runs, which those who may read it know of anyway.</summary>
    public bool PassesPasswordLocks => true;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (request.User.Identity?.IsAuthenticated != true)
            return new NotFoundResult();
        if (request.Value != CancelValue || !request.Request.HasJsonContentType())
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        CancelOperationRequest? body;
        try
        {
            body = await request.Request.ReadFromJsonAsync<CancelOperationRequest>();
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        }

        // One the user may not see is answered as one that isn't there
        if (body is null || operations.Find(body.Id) is not { } operation
            || !operations.VisibleTo(request.User, tree).Contains(operation))
            return new NotFoundObjectResult(texts.NotFound);
        if (!StorageOperations.MayCancel(request.User, operation))
            return new ObjectResult(texts.MayNotCancel) { StatusCode = StatusCodes.Status403Forbidden };

        return StorageOperations.OutermostOf(operation).Cancel(request.User) ? new OkResult() : new ConflictObjectResult(texts.IsFinishing);
    }
}
