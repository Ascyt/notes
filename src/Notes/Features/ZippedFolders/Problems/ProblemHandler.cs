using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Components.Transfer;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Operations;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// <c>POST /directory?problem=&lt;way&gt;</c> (<see cref="ProblemSolution"/>) with <c>{ "found": "…", "password": "…" }</c>: what an admin does
/// about a problem of an archived folder (docs/development/storage-operations.md, Directories that need attention). <c>found</c> is what the
/// page showed (<see cref="ProblemSolver.FingerprintOf"/>): if it isn't what is on the disk any more, nothing is done (409). Unlocking is for
/// whoever knows the password. <c>GET /directory?problem=compare</c> answers which entries next to the archive are in the directory with the
/// same contents: <c>{ "same": ["…"] }</c>.
/// </summary>
public sealed class ProblemHandler(ArchivedFolders archives, FolderProblemFinder problemFinder, ProblemSolver solver,
    FolderPasswords folderPasswords, ArchivePasswordPrompt passwordPrompt, AccessTree tree, EntryLocks entryLocks,
    StorageOperations operations, ITransferService transfer, ConfigHandler configHandler, EntryTexts entryTexts, ProblemTexts texts,
    ILogger<ProblemHandler> logger) : IEntryGetAction, IEntryPostAction
{
    public const string ProblemParameter = "problem";
    private const string CompareValue = "compare";

    /// <summary>Whether the request needs what is in the folder (which is unzipped for it), not only the folder as a whole.</summary>
    public static bool NeedsContents(HttpRequest request)
        => request.Query[ProblemParameter].ToString() is var value
           && (value == CompareValue || value == NameOf(ProblemSolution.PutIn));

    /// <summary>The value of the parameter for the way out.</summary>
    public static string NameOf(ProblemSolution way) => JsonNamingPolicy.CamelCase.ConvertName(way.ToString());

    private sealed record ProblemRequest(string? Found, string? Password);

    public string Parameter => ProblemParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> GetAsync(EntryRequest request)
    {
        if (request.Value != CompareValue)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        if (!tree.CanManageConfiguration(request.User))
            return new ObjectResult(texts.AdminsOnly) { StatusCode = StatusCodes.Status403Forbidden };

        string folder = archives.OuterOf(request.PhysicalPath);
        if (archives.MountedAt(folder) is not { } mounted)
            return new ConflictObjectResult(texts.ChangedSince);
        List<string> same = await Task.Run(() => NextToArchive.Read(folder).Entries
            .Where(entry => NextToArchive.HasSameContents(folder, mounted.PhysicalPath, entry, request.Context.RequestAborted))
            .Select(entry => entry.Name).ToList());
        return new JsonResult(new { same });
    }

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (Enum.GetValues<ProblemSolution>().Where(way => NameOf(way) == request.Value).ToList() is not [var way])
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        if (way == ProblemSolution.Unlock)
            return Unlock(request);
        if (!tree.CanManageConfiguration(request.User))
            return new ObjectResult(texts.AdminsOnly) { StatusCode = StatusCodes.Status403Forbidden };
        if (operations.WhyNoneMayBegin is { } switchedOff)
            return new ConflictObjectResult(switchedOff);
        if (!Directory.Exists(request.PhysicalPath) || await ReadBodyAsync(request.Request) is not { Found: { } found } body)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);

        string folder = archives.OuterOf(request.PhysicalPath);
        try
        {
            // These lock what they take themselves
            if (way is ProblemSolution.TurnOn or ProblemSolution.DeleteDirectory)
            {
                FolderProblemKind about = way == ProblemSolution.TurnOn ? FolderProblemKind.ArchiveNotTurnedOn : FolderProblemKind.UnreadableArchive;
                if (problemFinder.LookForProblems(folder).All(problem => problem.Kind != about) || ProblemSolver.FingerprintOf(folder, about) != found)
                    return new ConflictObjectResult(texts.ChangedSince);
                return way == ProblemSolution.TurnOn
                    ? await configHandler.TurnArchivingOnAsync(request.Context, folder)
                    : await DeleteDirectoryAsync(request);
            }

            if (OperationOf(way) is { } kind)
                return await SolveAsOperationAsync(request, way, kind, folder, found, body.Password);

            using (await entryLocks.EnterOrRefuseAsync(folder))
                return AnswerTo(way switch
                {
                    ProblemSolution.KeepCopy => await solver.KeepCopyAsync(folder, found),
                    ProblemSolution.Confirm => await solver.ConfirmLostCopyAsync(folder),
                    ProblemSolution.TryToOpen => await solver.TryToOpenAgainAsync(folder),
                    _ => body.Password is { Length: > 0 } password
                        ? await solver.OpenWithPasswordAsync(folder, found, password)
                        : SolvingResult.PasswordNeeded
                });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Failed(e, way, folder);
        }
    }

    /// <summary>What it is in the list of operations, for those that work on what is on the disk (the others are done at once).</summary>
    private static (OperationKind Kind, IReadOnlyList<string> Steps)? OperationOf(ProblemSolution way) => way switch
    {
        ProblemSolution.PutIn => (OperationKind.PuttingIntoArchived, WorkSteps.PuttingIntoArchived),
        ProblemSolution.DeleteFiles => (OperationKind.DeletingNextToArchive, WorkSteps.DeletingForGood),
        ProblemSolution.UnzipHere => (OperationKind.UnzippingIntoDirectory, WorkSteps.Unzipping),
        ProblemSolution.DeleteArchive => (OperationKind.DeletingArchive, WorkSteps.DeletingForGood),
        ProblemSolution.KeepArchive => (OperationKind.DeletingUnzippedCopy, WorkSteps.DeletingForGood),
        _ => null
    };

    private async Task<IActionResult> SolveAsOperationAsync(EntryRequest request, ProblemSolution way,
        (OperationKind Kind, IReadOnlyList<string> Steps) operationKind, string folder, string found, string? password)
    {
        using WorkProgress work = new(operationKind.Steps);
        using RunningOperation operation = operations.Begin(operationKind.Kind, archives.WhereItIsNow(folder), work, request.User,
            id: StorageOperations.IdNamedBy(request.Request));
        try
        {
            Solving solving;
            using (await entryLocks.EnterAsync([folder], work))
                solving = way switch
                {
                    ProblemSolution.PutIn => await solver.PutNextToArchiveIntoAsync(folder, found, request.User, work),
                    ProblemSolution.DeleteFiles => await solver.DeleteNextToArchiveAsync(folder, found, work),
                    ProblemSolution.UnzipHere => await solver.UnzipIntoPlaceAsync(folder, found, password is "" ? null : password, work),
                    ProblemSolution.DeleteArchive => await solver.DeleteArchiveAsync(folder, found, work),
                    _ => await solver.KeepArchiveAsync(folder, found, work)
                };
            operation.EndAs(solving.Result == SolvingResult.Solved ? new OperationEnd(OperationOutcome.Done)
                : new OperationEnd(OperationOutcome.Failed, solving.Result == SolvingResult.InUse ? OperationReason.InUse : OperationReason.ToldElsewhere));
            return AnswerTo(solving);
        }
        catch (OperationCanceledException) when (work.IsCancelled)
        {
            operation.EndAs(OperationOutcome.Stopped);
            return new ConflictObjectResult(texts.Cancelled);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            operation.EndAs(OperationEnd.Failed(e));
            return Failed(e, way, folder);
        }
    }

    private ObjectResult Failed(Exception e, ProblemSolution way, string folder)
    {
        logger.LogError(e, "Solving the problem of {folder} ({way}) failed", folder, way);
        return OperationEnd.ReasonOf(e) == OperationReason.InUse
            ? new ConflictObjectResult(texts.InUse)
            : new ObjectResult(texts.Failed) { StatusCode = StatusCodes.Status500InternalServerError };
    }

    private IActionResult AnswerTo(Solving solving) => solving.Result switch
    {
        SolvingResult.Solved => new OkResult(),
        SolvingResult.ChangedSince => new ConflictObjectResult(texts.ChangedSince),
        SolvingResult.InUse => new ConflictObjectResult(texts.InUse),
        SolvingResult.PasswordNeeded => new BadRequestObjectResult(texts.PasswordNeeded),
        SolvingResult.PasswordDoesNotOpen => new BadRequestObjectResult(texts.PasswordDoesNotOpen),
        SolvingResult.HoldsLinks => new ConflictObjectResult(texts.HoldsLinks([.. solving.Names ?? []])),
        _ => new ConflictObjectResult(texts.ArchiveNotReadable)
    };

    /// <summary>The ordinary deleting: it leaves what can't be unzipped zipped, for an admin.</summary>
    private async Task<IActionResult> DeleteDirectoryAsync(EntryRequest request)
    {
        if (request.IsRoot)
            return new BadRequestObjectResult(entryTexts.RootCantBeDeleted);
        TransferResult result = await transfer.RunAsync(request.User, TransferKind.Delete, request.PhysicalPath, [request.VirtualPath],
            operationId: StorageOperations.IdNamedBy(request.Request));
        return result.IsSuccess ? new OkResult() : new ObjectResult(result.Message) { StatusCode = result.StatusCode };
    }

    /// <summary>Asks for the password the folder waits for, unless the app knows it by now (the page sends this again once it was typed).</summary>
    private IActionResult Unlock(EntryRequest request)
    {
        string folder = archives.OuterOf(request.PhysicalPath);
        if (folderPasswords.UnknownPasswordToZipAtOrBelow([request.PhysicalPath]) is { } needed)
            return passwordPrompt.Ask(request.Context, needed, request.PhysicalPath);
        _ = problemFinder.LookForProblems(folder);
        return new OkResult();
    }

    private static async Task<ProblemRequest?> ReadBodyAsync(HttpRequest request)
    {
        // ReadFromJsonAsync throws something other than a JsonException for a body that isn't sent as JSON
        if (!request.HasJsonContentType())
            return null;
        try
        {
            return await request.ReadFromJsonAsync<ProblemRequest>();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
