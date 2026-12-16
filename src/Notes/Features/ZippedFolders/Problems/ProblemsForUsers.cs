using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// Who is told what about the problems of folders, and what of a user's a problem stands in the way of. Who may read a folder (as if no
/// password locked it) may know which problem it has; what exactly was found is for admins.
/// </summary>
public sealed class ProblemsForUsers(FolderProblems problems, FolderProblemFinder problemFinder, ArchivedFolders archives, AccessTree tree,
    PasswordLocks locks, IPathService paths, ProblemTexts texts)
{
    /// <summary>All problems of folders that the user may read, by the folder.</summary>
    public List<FolderWithProblem> VisibleTo(ClaimsPrincipal user)
        => user.Identity?.IsAuthenticated == true ? [.. problems.All.Where(found => MayRead(user, found.Folder))] : [];

    /// <summary>The mark after the name of the directory (physical), or null if it has no problem that the user may know of. From memory.</summary>
    public _ProblemMark? MarkOf(ClaimsPrincipal user, string physicalDirectory)
    {
        if (problems.IsEmpty || problemFinder.ProblemsOf(physicalDirectory) is not { Count: > 0 } found || !MayRead(user, archives.OuterOf(physicalDirectory)))
            return null;
        return new _ProblemMark { Kinds = [.. found.Select(problem => problem.Kind)], KeepsItClosed = found.Any(problem => problem.KeepsItClosed) };
    }

    public bool MayRead(ClaimsPrincipal user, string folder)
    {
        using IDisposable ignoring = locks.IgnoringLocks();
        return tree.CanOpen(user, new DirectoryInfo(archives.WhereItIsNow(folder)));
    }

    public bool MayKnowOf(ClaimsPrincipal user, string folder)
    {
        using IDisposable ignoring = locks.IgnoringLocks();
        return tree.IsKnown(user, archives.WhereItIsNow(folder));
    }

    /// <summary>
    /// Why the user can't change the entries (physical paths) so: a folder at or in them has a problem that forbids it. Looked for now. One the
    /// user doesn't know of isn't told of (what they don't know of stays behind, or keeps them from it in another way).
    /// </summary>
    public string? WhyNotChanged(ClaimsPrincipal user, FolderChange change, IReadOnlyList<string> physicalPaths)
        => problemFinder.ProblemAgainst(change, physicalPaths, folder => MayKnowOf(user, folder)) is { } found ? Refusal(user, found) : null;

    /// <summary>
    /// Why archiving that the configuration of the folder (physical) sets up can't be turned off. If it is because of a folder below that the user
    /// doesn't know of, only the folder itself is named.
    /// </summary>
    public string? WhyNotTurnedOff(ClaimsPrincipal user, string folder)
        => problemFinder.ProblemAgainstTurningOff(folder) is not { } found ? null
            : MayKnowOf(user, found.Folder) ? Refusal(user, found)
            : texts.RefusedWithoutReason(AddressOf(folder));

    /// <summary>Why something at or in the entries (physical paths) couldn't be unzipped, as far as that is known; nothing is looked for.</summary>
    public string? WhyNotOpened(ClaimsPrincipal user, IReadOnlyList<string> physicalPaths)
        => problems.All.FirstOrDefault(found => found.Problem.KeepsItClosed && MayKnowOf(user, found.Folder)
                && physicalPaths.Any(path => IsSameOrInside(archives.WhereItIsNow(found.Folder), path))) is { } closed
            ? Refusal(user, closed)
            : null;

    /// <summary>Why something can't be done, as far as the user may know.</summary>
    public string Refusal(ClaimsPrincipal user, FolderWithProblem found)
        => MayRead(user, found.Folder)
            ? texts.Refused(AddressOf(found.Folder), found.Problem.Kind)
            : texts.RefusedWithoutReason(AddressOf(found.Folder));

    /// <summary>The address of the folder (physical), also while its copy is at its place, as a person reads it.</summary>
    public string AddressOf(string folder) => "/" + VirtualPathOf(folder);

    /// <summary>The virtual path of the folder (physical), without slashes at either end.</summary>
    public string VirtualPathOf(string folder)
        => paths.ToVirtualPath(folder) is var shown and not "." ? shown.Trim('/') : "";
}
