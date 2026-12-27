using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;

namespace Notes.Features.Operations;

/// <summary>A storage operation that runs now, as the pages of a user get it.</summary>
/// <param name="PartOf">The one it is a part of, under which it is shown, and which is what can be cancelled.</param>
/// <param name="Title">What it does ("Zipping").</param>
/// <param name="Directory">The address of the directory it runs in.</param>
/// <param name="User">Who started it.</param>
/// <param name="Entries">Those of the page's directory that it works on, for their marks.</param>
public sealed record OperationForPage(Guid Id, Guid? PartOf, string Title, string Directory, string User, WorkStatus Status, bool CanCancel,
    bool Cancelling, IReadOnlyList<EntryInWork> Entries);

/// <summary>An entry of the page's directory that an operation works on, or that is on its way there.</summary>
/// <param name="Path">Its virtual path.</param>
/// <param name="IsArriving">Whether it isn't there yet.</param>
public sealed record EntryInWork(string Path, string Name, bool IsArriving);

/// <summary>
/// The storage operations that run now which a user may see (<see cref="StorageOperations.VisibleTo"/>), the most recent first: for the dialog
/// that lists them (<see cref="_OperationsModal"/>) and what the pages are told of them (<see cref="OperationsLiveUpdates"/>).
/// </summary>
public sealed class OperationsForPages(StorageOperations operations, AccessTree tree, OperationTexts texts, IPathService path)
{
    /// <param name="directory">The virtual path of the page's entry, if it is one's: the entries in it that are worked on are told too.</param>
    public IReadOnlyList<OperationForPage> VisibleTo(ClaimsPrincipal user, string? directory = null)
        => [.. operations.VisibleTo(user, tree).Select(operation => new OperationForPage(
            Id: operation.Id,
            PartOf: operation.PartOf?.Id,
            Title: texts.Name(operation.Kind),
            Directory: DirectoryOf(operation),
            User: operation.UserName ?? texts.TheApp,
            Status: operations.StatusFor(user, operation.Work.Status, tree),
            CanCancel: operation.PartOf is null && StorageOperations.MayCancel(user, operation),
            Cancelling: operation.IsCancelled,
            Entries: directory is null ? [] : [.. operation.Entries
                .Where(entry => IsDirectlyIn(directory, entry.VirtualPath) && MayKnowOf(user, entry))
                .Select(entry => new EntryInWork(entry.VirtualPath, entry.VirtualPath[(entry.VirtualPath.LastIndexOf('/') + 1)..],
                    IsArriving: entry.ComesFrom is not null))]))];

    private static bool IsDirectlyIn(string directory, string entry)
        => entry != "" && string.Equals(entry.Contains('/') ? entry[..entry.LastIndexOf('/')] : "", directory.Trim('/'),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>One on its way is known by where it comes from: who may not open that isn't told its name.</summary>
    private bool MayKnowOf(ClaimsPrincipal user, OperationEntry entry)
        => path.ToPhysicalPath(entry.ComesFrom ?? entry.VirtualPath) is { } physical && tree.CanOpen(user, physical);

    /// <summary>The address of the directory it runs in: the folder itself for one of a folder, the folder a file is in for one of a file.</summary>
    private static string DirectoryOf(StorageOperation operation)
        => VirtualPaths.ToAddress(operation.IsOfFile && operation.VirtualPath.Contains('/')
            ? operation.VirtualPath[..operation.VirtualPath.LastIndexOf('/')]
            : operation.IsOfFile ? "" : operation.VirtualPath);
}
