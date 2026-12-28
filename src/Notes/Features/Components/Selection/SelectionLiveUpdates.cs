using Notes.Features.Live;
using Notes.Features.Operations;
using Notes.Features.Passwords;

namespace Notes.Features.Components.Selection;

/// <summary>
/// Tells each page its user's selection (the message <see cref="MessageName"/>, as <c>GET ?selection</c> answers: <see cref="SelectionView"/>),
/// for the selection card and the boxes of the listing (_SelectionBar.ts): again at once when it is changed in another tab, a transfer of it
/// begins or ends, or an archived folder is zipped or unzipped (what the card says about a selected one), and while a transfer runs, how far
/// it got every <see cref="LiveUpdates.ProgressEvery"/>.
/// </summary>
/// <remarks>
/// Telling a page the selection doesn't keep it longer (<see cref="ISelectionService.Peek"/>): one nobody changed or asked about for a while is
/// still forgotten, while its pages are open. They are then told an empty one, which they only show once they change it.
/// </remarks>
public sealed class SelectionLiveUpdates(ISelectionService selection, SelectionStatusReader status, StorageOperations operations,
    Auth.AccessTree tree, Bridges.EntryLocations locations, LiveConnections connections, PasswordLocks locks, TimeProvider time,
    ILogger<SelectionLiveUpdates> logger)
    : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "selection";

    protected override string Message => MessageName;

    protected override bool IsMoving => selection.AnyTransferring;

    // (Zipping and unzipping an archived folder are storage operations: they begin and end with them)
    protected override IDisposable ListenToChanges(Action wake) => All(
        Listening(() => selection.Changed += wake, () => selection.Changed -= wake),
        Listening(() => operations.Changed += wake, () => operations.Changed -= wake));

    protected override object DataFor(LiveConnection connection)
    {
        // (As GET ?selection: without Read on the root there is no selection)
        bool hasOne = connection.UserId is not null && tree.GetAccess(connection.User, locations.Root.PhysicalPath).CanRead;
        SelectionSnapshot snapshot = (hasOne ? selection.Peek(connection.UserId!) : null) ?? SelectionSnapshot.Empty;
        if (snapshot.Work is { } work)
            snapshot = snapshot with { Work = operations.StatusFor(connection.User, work, tree) };
        return SelectionView.Of(snapshot, status.Of(connection.User, snapshot.Paths));
    }
}
