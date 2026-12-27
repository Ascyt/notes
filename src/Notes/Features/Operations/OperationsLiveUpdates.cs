using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Operations;

/// <summary>
/// Tells each page the storage operations that run now which its user may see (<see cref="StorageOperations.VisibleTo"/>), the most recent
/// first, for the button of the navbar and its dialog (_Operations.ts): the message <see cref="MessageName"/> with a list of <see
/// cref="OperationForPage"/>. Again at once when one begins, ends or is told to stop, and while any run, how far
/// they got every <see cref="LiveUpdates.ProgressEvery"/>.
/// </summary>
public sealed class OperationsLiveUpdates(StorageOperations operations, OperationsForPages forPages, LiveConnections connections,
    PasswordLocks locks, TimeProvider time, ILogger<OperationsLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "operations";

    protected override string Message => MessageName;

    protected override bool IsMoving => operations.Running.Count > 0;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => operations.Changed += wake, () => operations.Changed -= wake);

    protected override object DataFor(LiveConnection connection)
        => forPages.VisibleTo(connection.User, connection.EntryPath);
}
