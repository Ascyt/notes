using Notes.Features.Auth;
using Notes.Features.Auth.Locking;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Passwords;

namespace Notes.Features.Live.Tabs;

/// <summary>
/// Tells each page the open tabs (the message <see cref="MessageName"/>), for the button of the navbar and its dialog (_OpenTabs.ts): an admin
/// every user's, anyone else only their own. <c>[ { userId, name, isAdmin, isLocked, tabs: [ { page, entry, opened, lastChange, editing, ip } ] } ]</c>,
/// the page's own user first; a tab is a page of an entry, however many connections it has. Again when one opens or closes, when one starts or
/// stops editing live, when a user is locked or unlocked, and when one changed something (at most every <see cref="OpenTabs.TellChangesEvery"/>).
/// </summary>
/// <remarks>
/// <c>entry</c> is the address of the entry the page says it has open: its own word, shown to its own user and to admins, who may see
/// everything anyway. The app's own pages (login, errors, …) aren't listed: they are no tab of the notes worth closing, and their addresses
/// aren't sent where nothing needs them.
/// </remarks>
public sealed class OpenTabsLiveUpdates(OpenTabs tabs, LiveDocuments documents, LockedUsers lockedUsers, LiveConnections connections, PasswordLocks locks, TimeProvider time,
    ILogger<OpenTabsLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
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

    protected override object DataFor(LiveConnection connection)
    {
        bool isAdmin = connection.User.IsInRole(AppAccess.AdminRole);
        HashSet<Guid> editing = documents.EditingPages();
        // (A page that reconnects stays listed meanwhile, instead of going and coming back)
        return Connections.Listed
            .Where(open => open.UserId is not null && open.PageId is not null && open.EntryPath is not null
                && (isAdmin || open.UserId == connection.UserId))
            .GroupBy(open => open.UserId!)
            .OrderBy(user => user.Key != connection.UserId)
            .ThenBy(user => NameOf(user.First()), StringComparer.OrdinalIgnoreCase)
            .Select(user => new
            {
                userId = user.Key,
                name = NameOf(user.First()),
                isAdmin = user.First().User.IsInRole(AppAccess.AdminRole),
                isLocked = lockedUsers.IsLocked(user.First().User),
                tabs = user.GroupBy(open => open.PageId!.Value)
                    .Select(page => page.First())
                    .OrderBy(page => page.OpenedAt ?? DateTimeOffset.MaxValue)
                    .Select(page => new
                    {
                        page = page.PageId,
                        entry = VirtualPaths.ToAddress(page.EntryPath is "" ? "." : page.EntryPath!),
                        opened = page.OpenedAt,
                        lastChange = tabs.LastChangeOf(user.Key, page.PageId!.Value),
                        editing = editing.Contains(page.PageId!.Value),
                        ip = page.IpAddress
                    }).ToList()
            }).ToList();
    }

    private static string NameOf(LiveConnection connection)
        => connection.User.FindFirst(UserClaims.UserName)?.Value ?? connection.UserId ?? "";
}
