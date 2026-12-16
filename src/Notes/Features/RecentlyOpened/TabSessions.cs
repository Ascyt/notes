using Notes.Features.Live;

namespace Notes.Features.RecentlyOpened;

/// <summary>
/// The last entry each tab of a user showed, open or closed, on whatever device (docs/preferences/listing.md, Recently opened), known from the
/// live connections of their pages. In memory, at most <see cref="MaxTabsPerUser"/> for each user: after a restart, the pages that are open
/// connect again.
/// </summary>
/// <remarks>
/// What a page says it has open, and which tab it is in, is its own word. It is only told to the same user, and whoever tells it checks what
/// they may see (<see cref="RecentlyOpenedLiveUpdates"/>).
/// </remarks>
public sealed class TabSessions(LiveConnections connections, TimeProvider time, ILogger<TabSessions> logger) : IHostedService
{
    public const int MaxTabsPerUser = 100;

    /// <param name="Page">The page it showed last.</param>
    /// <param name="EntryPath">The entry of that page, as the page named it (<see cref="LiveConnection.EntryPath"/>).</param>
    private sealed record TabSession(Guid Tab, Guid Page, string EntryPath, DateTimeOffset OpenedAt);

    private readonly Dictionary<string, Dictionary<Guid, TabSession>> _byUser = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private DateTimeOffset _startedAt;

    /// <summary>What was recently opened may have changed: a page of an entry connected.</summary>
    public event Action? Changed;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _startedAt = time.GetUtcNow();
        connections.Connected += PageOpened;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        connections.Connected -= PageOpened;
        return Task.CompletedTask;
    }

    /// <summary>
    /// The entries the user's tabs (but <paramref name="exceptTab"/>) showed last, the latest first, each once, as their pages named them.
    /// </summary>
    public IReadOnlyList<string> RecentEntriesOf(string userId, Guid? exceptTab = null)
    {
        lock (_lock)
        {
            return _byUser.TryGetValue(userId, out Dictionary<Guid, TabSession>? tabs)
                ? [.. tabs.Values.Where(tab => tab.Tab != exceptTab).OrderByDescending(tab => tab.OpenedAt).Select(tab => tab.EntryPath).Distinct(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
    }

    private void PageOpened(LiveConnection page)
    {
        // (On a page of the app itself, the tab keeps the entry it showed before)
        if (page is not { UserId: { } userId, TabId: { } tab, PageId: { } pageId, EntryPath: { } entry })
            return;
        DateTimeOffset now = time.GetUtcNow();
        lock (_lock)
        {
            if (!_byUser.TryGetValue(userId, out Dictionary<Guid, TabSession>? tabs))
                _byUser[userId] = tabs = [];
            TabSession? before = tabs.GetValueOrDefault(tab);
            // A page that connects again was opened when it was. One that was open before the app started says when itself; any other was
            // opened now, whatever it says (the clock of its device may be wrong)
            DateTimeOffset openedAt = before?.Page == pageId ? before.OpenedAt
                : before is null && page.OpenedAt is { } said && said < _startedAt ? said
                : now;
            tabs[tab] = new TabSession(tab, pageId, entry, openedAt);
            if (tabs.Count > MaxTabsPerUser)
                _ = tabs.Remove(tabs.Values.MinBy(session => session.OpenedAt)!.Tab);
        }

        try
        {
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell the pages what was recently opened");
        }
    }
}
