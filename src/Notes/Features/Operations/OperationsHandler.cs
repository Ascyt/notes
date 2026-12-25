using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.EntryActions;
using Notes.Features.Operations.Switching;

namespace Notes.Features.Operations;

/// <summary>Body of a cancel: the id of the operation.</summary>
public sealed record CancelOperationRequest(Guid Id);

/// <summary>Body of a switch: whether storage operations are on from now on.</summary>
public sealed record SwitchOperationsRequest(bool? On);

/// <summary>
/// <c>POST /?operations=cancel</c> with <c>{ "id": … }</c> cancels a storage operation that runs, if the user may (who started it, and admins):
/// the button of a row of the list that the page is told (<see cref="OperationsLiveUpdates"/>). Asked of any entry; nobody who isn't logged in
/// has any (404). <c>POST /?operations=switch</c> with <c>{ "on": false }</c> switches all of them off, or on again, for admins
/// (<see cref="StorageOperationsSwitch"/>).
/// </summary>
public sealed class OperationsHandler(StorageOperations operations, StorageOperationsSwitch storageSwitch, AccessTree tree, OperationTexts texts,
    EntryTexts entryTexts)
    : IEntryPostAction
{
    public const string OperationsParameter = "operations";
    public const string CancelValue = "cancel";
    public const string SwitchValue = "switch";

    public string Parameter => OperationsParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    /// <summary>Cancelling says no more than where something runs, which those who may read it know of anyway.</summary>
    public bool PassesPasswordLocks => true;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (request.User.Identity?.IsAuthenticated != true)
            return new NotFoundResult();
        if (request.Value is not (CancelValue or SwitchValue) || !request.Request.HasJsonContentType())
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        try
        {
            return request.Value == CancelValue
                ? Cancel(request, await request.Request.ReadFromJsonAsync<CancelOperationRequest>())
                : Switch(request, await request.Request.ReadFromJsonAsync<SwitchOperationsRequest>());
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        }
    }

    private IActionResult Switch(EntryRequest request, SwitchOperationsRequest? body)
    {
        if (!request.User.IsInRole(AppAccess.AdminRole))
            return new ObjectResult(texts.AdminsSwitch) { StatusCode = StatusCodes.Status403Forbidden };
        if (body?.On is not { } on)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        return storageSwitch.Set(on, request.User.Identity?.Name ?? "an unknown admin")
            ? new OkResult()
            : new ObjectResult(texts.SwitchNotSaved) { StatusCode = StatusCodes.Status500InternalServerError };
    }

    private IActionResult Cancel(EntryRequest request, CancelOperationRequest? body)
    {
        // One the user may not see is answered as one that isn't there
        if (body is null || operations.Find(body.Id) is not { } operation
            || !operations.VisibleTo(request.User, tree).Contains(operation))
            return new NotFoundObjectResult(texts.NotFound);
        if (!StorageOperations.MayCancel(request.User, operation))
            return new ObjectResult(texts.MayNotCancel) { StatusCode = StatusCodes.Status403Forbidden };

        return StorageOperations.OutermostOf(operation).Cancel(request.User) ? new OkResult() : new ConflictObjectResult(texts.IsFinishing);
    }
}
