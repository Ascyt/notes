using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Passwords;

namespace Notes.Features.Live.Tabs;

/// <summary>
/// Tells each page of an entry who else has it open, and the page of a directory also which of its entries other users have open (the message
/// <see cref="MessageName"/>), for the card "Also here" and the names next to the entries in the listing (_OpenTabs.ts):
/// <c>{ here: [ user ], entries: [ { entry, users: [ user ] } ] }</c>, each user <c>{ userId, name, editing }</c>, <c>entry</c> the name of
/// the entry in the directory. A folder in the listing counts a tab open on anything inside it as well; <c>editing</c> says that one of the
/// user's tabs there edits its file live. Again when a page opens or closes, and when one starts or stops editing.
/// </summary>
/// <remarks>
/// A tab counts for the page only where both may see it: its own user may open what it has open (it names that itself, so it can't claim to
/// be where it couldn't be), and so may the page's user, for the listing with every entry from the directory down to it listed for them (a tab
/// inside an unlisted folder doesn't tell of that folder). The page's own user isn't told of their own tabs.
/// </remarks>
public sealed class EntryViewersLiveUpdates(LiveDocuments documents, IPathService paths, AccessTree tree, LiveConnections connections,
    PasswordLocks locks, TimeProvider time, ILogger<EntryViewersLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "entryViewers";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    /// <summary>A tab where its own user may be: what it has open, by its path as the entries name it (as on disk).</summary>
    private sealed record OpenEntry(string UserId, string Name, string VirtualPath, string PhysicalPath, bool Editing);

    // The tabs of this round, found once for all pages (BeforeTelling)
    private List<OpenEntry> _openEntries = [];

    protected override IDisposable ListenToChanges(Action wake)
    {
        void closed(LiveConnection connection) => wake();
        return All(
            Listening(() => documents.EditorsChanged += wake, () => documents.EditorsChanged -= wake),
            Listening(() => Connections.Disconnected += closed, () => Connections.Disconnected -= closed),
            Listening(() => Connections.ReconnectWaitEnded += wake, () => Connections.ReconnectWaitEnded -= wake));
    }

    protected override void BeforeTelling(IReadOnlyCollection<LiveConnection> open)
    {
        HashSet<Guid> editing = documents.EditingPages();
        List<OpenEntry> openEntries = [];
        // (A tab is a page, however many connections it has. One that reconnects stays meanwhile, instead of going and coming back)
        foreach (LiveConnection tab in Connections.Listed.Where(tab => tab.UserId is not null && tab.PageId is not null && tab.EntryPath is not null)
                     .DistinctBy(tab => tab.PageId))
        {
            if (paths.ToPhysicalPath(tab.EntryPath!) is not { } physicalPath)
                continue;
            using (Locks.WithUnlocks(tab.Unlocks))
            {
                if (!tree.CanOpen(tab.User, physicalPath))
                    continue;
            }
            openEntries.Add(new OpenEntry(tab.UserId!, tab.User.FindFirst(UserClaims.UserName)?.Value ?? tab.UserId!,
                paths.ToVirtualPath(physicalPath), physicalPath, editing.Contains(tab.PageId!.Value)));
        }
        _openEntries = openEntries;
    }

    private static readonly object Nobody = new { here = Array.Empty<object>(), entries = Array.Empty<object>() };

    protected override object DataFor(LiveConnection connection)
    {
        if (_openEntries.Count == 0 || connection.EntryPath is not { } entry || paths.ToPhysicalPath(entry) is not { } physicalPath
            || !tree.CanOpen(connection.User, physicalPath))
            return Nobody;

        string virtualPath = paths.ToVirtualPath(physicalPath);
        List<OpenEntry> others = [.. _openEntries.Where(open => open.UserId != connection.UserId)];
        // The same entry, by its path as the entries name it
        List<OpenEntry> here = [.. others.Where(open => open.VirtualPath == virtualPath)];
        if (!Directory.Exists(physicalPath))
            return new { here = UsersOf(here), entries = Array.Empty<object>() };

        // (The root's virtual path is ".")
        string prefix = virtualPath is "." or "" ? "" : virtualPath + "/";
        return new
        {
            here = UsersOf(here),
            entries = others
                .Where(open => open.VirtualPath.Length > prefix.Length && open.VirtualPath != "."
                    && open.VirtualPath.StartsWith(prefix, StringComparison.Ordinal) && Sees(connection.User, open, prefix))
                .GroupBy(open => open.VirtualPath[prefix.Length..].Split('/')[0])
                .OrderBy(child => child.Key, StringComparer.OrdinalIgnoreCase)
                .Select(child => new { entry = child.Key, users = UsersOf(child) })
                .ToList()
        };
    }

    // Each user once (with several tabs there: editing if one of them does), by name
    private static List<object> UsersOf(IEnumerable<OpenEntry> tabs)
        => [.. tabs.GroupBy(open => open.UserId)
            .Select(user => new { userId = user.Key, name = user.First().Name, editing = user.Any(open => open.Editing) })
            .OrderBy(user => user.name, StringComparer.OrdinalIgnoreCase)];

    // Whether the user may open what the tab has open, and has it and every entry above it up to the directory listed
    private bool Sees(ClaimsPrincipal user, OpenEntry open, string prefix)
    {
        if (!tree.CanOpen(user, open.PhysicalPath))
            return false;
        string[] steps = open.VirtualPath[prefix.Length..].Split('/');
        string path = prefix;
        foreach (string step in steps)
        {
            path += step;
            if (paths.ToPhysicalPath(path) is not { } physical || !tree.GetAccess(user, physical).Listed)
                return false;
            path += "/";
        }
        return true;
    }
}
