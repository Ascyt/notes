using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;

namespace Notes.Features.Operations;

/// <summary>A storage operation that runs now, as the pages of a user get it.</summary>
/// <param name="PartOf">The one it is a part of, under which it is shown, and which is what can be cancelled.</param>
/// <param name="Title">What it does ("Zipping").</param>
/// <param name="Directory">The address of the directory it runs in.</param>
/// <param name="User">Who started it.</param>
public sealed record OperationForPage(Guid Id, Guid? PartOf, string Title, string Directory, string User, WorkStatus Status, bool CanCancel,
    bool Cancelling);

/// <summary>
/// The storage operations that run now which a user may see (<see cref="StorageOperations.VisibleTo"/>), the most recent first: for the dialog
/// that lists them (<see cref="_OperationsModal"/>) and what the pages are told of them (<see cref="OperationsLiveUpdates"/>).
/// </summary>
public sealed class OperationsForPages(StorageOperations operations, AccessTree tree, OperationTexts texts)
{
    public IReadOnlyList<OperationForPage> VisibleTo(ClaimsPrincipal user)
        => [.. operations.VisibleTo(user, tree).Select(operation => new OperationForPage(
            Id: operation.Id,
            PartOf: operation.PartOf?.Id,
            Title: texts.Name(operation.Kind),
            Directory: DirectoryOf(operation),
            User: operation.UserName ?? texts.TheApp,
            Status: operations.StatusFor(user, operation.Work.Status, tree),
            CanCancel: operation.PartOf is null && StorageOperations.MayCancel(user, operation),
            Cancelling: operation.IsCancelled))];

    /// <summary>The address of the directory it runs in: the folder itself for one of a folder, the folder a file is in for one of a file.</summary>
    private static string DirectoryOf(StorageOperation operation)
        => VirtualPaths.ToAddress(operation.IsOfFile && operation.VirtualPath.Contains('/')
            ? operation.VirtualPath[..operation.VirtualPath.LastIndexOf('/')]
            : operation.IsOfFile ? "" : operation.VirtualPath);
}
