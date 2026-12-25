using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Fragments;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Features.Operations;

/// <summary>The dialog of the storage operations that run now and the archived folders that need attention.</summary>
public class _OperationsModal : PageModel
{
    public required IReadOnlyList<OperationForPage> Operations { get; init; }
    public required IReadOnlyList<ProblemForPage> Problems { get; init; }

    /// <summary>Whether none is started now (<see cref="StorageOperations.AreSwitchedOn"/>).</summary>
    public required bool AreSwitchedOff { get; init; }

    /// <summary>
    /// Each operation with its parts (and theirs) after it, and how deep it is. A part whose operation isn't in the list (it isn't the user's to
    /// see) stands on its own.
    /// </summary>
    public IEnumerable<(OperationForPage Operation, int Depth)> InOrder
        => Operations.Where(operation => !Operations.Any(outer => outer.Id == operation.PartOf)).SelectMany(operation => WithParts(operation, 0));

    private IEnumerable<(OperationForPage Operation, int Depth)> WithParts(OperationForPage operation, int depth)
        => Operations.Where(part => part.PartOf == operation.Id).SelectMany(part => WithParts(part, depth + 1)).Prepend((operation, depth));
}

/// <summary><c>?fragment=operations</c>, for whoever is logged in.</summary>
public sealed class OperationsDialog(OperationsForPages operations, ProblemsForPages problems, StorageOperations storageOperations) : IAppFragment
{
    public const string FragmentName = "operations";

    public string Name => FragmentName;

    public FragmentView? ViewFor(HttpContext context)
        => context.User.Identity?.IsAuthenticated == true
            ? new FragmentView("/Features/Operations/_OperationsModal.cshtml", new _OperationsModal
            {
                Operations = operations.VisibleTo(context.User),
                Problems = problems.VisibleTo(context.User),
                AreSwitchedOff = !storageOperations.AreSwitchedOn
            })
            : null;
}
