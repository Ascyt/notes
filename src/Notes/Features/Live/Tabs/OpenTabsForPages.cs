using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Auth.Locking;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Cards;

namespace Notes.Features.Live.Tabs;

/// <summary>A user with their open tabs, as the pages of a user get it.</summary>
public sealed record TabsOfUser(string UserId, string Name, bool IsAdmin, bool IsLocked, IReadOnlyList<OpenTab> Tabs);

/// <summary>An open tab: a page of an entry, however many connections it has.</summary>
/// <param name="Entry">
/// The address of the entry the page says it has open: its own word, shown to its own user and to admins, who may see everything anyway.
/// </param>
/// <param name="LastChange">When it last changed something, or null.</param>
/// <param name="HasCard">Whether pointing at the entry shows a card with what is in it, to who sees the tab.</param>
/// <param name="Editing">Whether it edits the entry live.</param>
public sealed record OpenTab(Guid Page, string Entry, DateTimeOffset? Opened, DateTimeOffset? LastChange, bool Editing, string? Ip,
    bool HasCard);

/// <summary>
/// The open tabs a user may see, for the dialog that lists them (<see cref="_OpenTabsModal"/>) and what the pages are told of them
/// (<see cref="OpenTabsLiveUpdates"/>): an admin every user's, their own first; anyone else only their own.
/// </summary>
/// <remarks>
/// The app's own pages (login, errors, …) aren't listed: they are no tab of an entry worth closing, and their addresses aren't sent where
/// nothing needs them.
/// </remarks>
public sealed class OpenTabsForPages(OpenTabs tabs, LiveDocuments documents, LockedUsers lockedUsers, LiveConnections connections, EntryCards cards)
{
    public IReadOnlyList<TabsOfUser> VisibleTo(ClaimsPrincipal viewer)
    {
        bool isAdmin = viewer.IsInRole(AppAccess.AdminRole);
        string? viewerId = viewer.FindFirst(UserClaims.UserId)?.Value;
        HashSet<Guid> editing = documents.EditingPages();
        // (A page that reconnects stays listed meanwhile, instead of going and coming back)
        return [.. connections.Listed
            .Where(open => open.UserId is not null && open.PageId is not null && open.EntryPath is not null
                && (isAdmin || open.UserId == viewerId))
            .GroupBy(open => open.UserId!)
            .OrderBy(user => user.Key != viewerId)
            .ThenBy(user => NameOf(user.First()), StringComparer.OrdinalIgnoreCase)
            .Select(user => new TabsOfUser(
                UserId: user.Key,
                Name: NameOf(user.First()),
                IsAdmin: user.First().User.IsInRole(AppAccess.AdminRole),
                IsLocked: lockedUsers.IsLocked(user.First().User),
                Tabs: [.. user.GroupBy(open => open.PageId!.Value)
                    .Select(page => page.First())
                    .OrderBy(page => page.OpenedAt ?? DateTimeOffset.MaxValue)
                    .Select(page => new OpenTab(
                        Page: page.PageId!.Value,
                        Entry: VirtualPaths.ToAddress(page.EntryPath is "" ? "." : page.EntryPath!),
                        Opened: page.OpenedAt,
                        LastChange: tabs.LastChangeOf(user.Key, page.PageId!.Value),
                        Editing: editing.Contains(page.PageId!.Value),
                        Ip: page.IpAddress,
                        HasCard: cards.HasCardAt(viewer, page.EntryPath!)))]))];
    }

    private static string NameOf(LiveConnection connection)
        => connection.User.FindFirst(UserClaims.UserName)?.Value ?? connection.UserId ?? "";
}
