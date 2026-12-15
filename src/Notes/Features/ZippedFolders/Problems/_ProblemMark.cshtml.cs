using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// The triangle after the name of an archived folder that needs attention, in the listing and the breadcrumb: red if it can't be opened, with
/// what it is as its tooltip (<see cref="ProblemsForUsers.MarkOf"/>).
/// </summary>
public class _ProblemMark : PageModel
{
    public IReadOnlyList<FolderProblemKind> Kinds { get; init; } = [];
    public bool KeepsItClosed { get; init; }
}
