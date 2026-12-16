using Notes.Features.Auth.Locking;
using Notes.Features.Editor.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Live.Tabs;

/// <summary>
/// Tells each page the open tabs its user may see (the message <see cref="MessageName"/>, a list of <see cref="TabsOfUser"/>), for the button of
/// the navbar and its dialog (_OpenTabs.ts). Again when one opens or closes, when one starts or stops editing live, when a user is locked or
/// unlocked, and when one changed something (at most every <see cref="OpenTabs.TellChangesEvery"/>).
/// </summary>
public sealed class OpenTabsLiveUpdates(OpenTabsForPages forPages, OpenTabs tabs, LiveDocuments documents, LockedUsers lockedUsers,
    LiveConnections connections, PasswordLocks locks, TimeProvider time, ILogger<OpenTabsLiveUpdates> logger)
    : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "openTabs";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    // (Opening wakes it anyway)
    protected override IDisposable ListenToChanges(Action wake)
    {
        void closed(LiveConnection connection) => wake();
        return All(
            Listening(() => tabs.Changed += wake, () => tabs.Changed -= wake),
            Listening(() => documents.EditorsChanged += wake, () => documents.EditorsChanged -= wake),
            Listening(() => lockedUsers.Changed += wake, () => lockedUsers.Changed -= wake),
            Listening(() => Connections.Disconnected += closed, () => Connections.Disconnected -= closed),
            Listening(() => Connections.ReconnectWaitEnded += wake, () => Connections.ReconnectWaitEnded -= wake));
    }

    protected override object DataFor(LiveConnection connection) => forPages.VisibleTo(connection.User);
}
