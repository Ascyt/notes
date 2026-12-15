using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Operations;

/// <summary>
/// Tells each page the storage operations that run now which its user may see (<see cref="StorageOperations.VisibleTo"/>), the most recent
/// first, for the button of the navbar and its dialog (_Operations.ts): the message <see cref="Message"/> with <c>[ { id, title, directory,
/// user, status, canCancel, cancelling, partOf } ]</c> (status: <see cref="WorkStatus"/>). Again at once when one begins, ends or is told to stop, and while any run, how far
/// they got every <see cref="LiveUpdates.ProgressEvery"/>.
/// </summary>
public sealed class OperationsLiveUpdates(StorageOperations operations, LiveConnections connections, AccessTree tree, PasswordLocks locks,
    OperationTexts texts, TimeProvider time, ILogger<OperationsLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "operations";

    protected override string Message => MessageName;

    protected override bool IsMoving => operations.Running.Count > 0;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => operations.Changed += wake, () => operations.Changed -= wake);

    protected override object DataFor(LiveConnection connection)
        => operations.VisibleTo(connection.User, tree).Select(operation => new
        {
            id = operation.Id,
            // (Shown under the one it is a part of, which is what can be cancelled)
            partOf = operation.PartOf?.Id,
            title = texts.Name(operation.Kind),
            directory = DirectoryOf(operation),
            user = operation.UserName ?? texts.TheApp,
            status = operations.StatusFor(connection.User, operation.Work.Status, tree),
            canCancel = operation.PartOf is null && StorageOperations.MayCancel(connection.User, operation),
            cancelling = operation.IsCancelled
        }).ToList();

    /// <summary>The address of the directory it runs in: the folder itself for one of a folder, the folder a file is in for one of a file.</summary>
    private static string DirectoryOf(StorageOperation operation)
        => VirtualPaths.ToAddress(operation.IsOfFile && operation.VirtualPath.Contains('/')
            ? operation.VirtualPath[..operation.VirtualPath.LastIndexOf('/')]
            : operation.IsOfFile ? "" : operation.VirtualPath);
}
