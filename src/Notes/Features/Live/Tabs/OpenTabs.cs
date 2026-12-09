using System.Collections.Concurrent;
using System.Security.Claims;
using Notes.Features.Auth;

namespace Notes.Features.Live.Tabs;

/// <summary>
/// What the list of open tabs (<see cref="OpenTabsLiveUpdates"/>, docs/development/live-connection.md "Open tabs") knows of a tab beyond its
/// live connection: when it last changed something (a live edit or a save), and closing it. A tab is a page with its id
/// (<see cref="LiveConnection.PageId"/>), of a user: it keeps both across its connections.
/// </summary>
/// <remarks>
/// Closing a tab is no logging out: the page is told (<see cref="ClosedMessage"/>), stops its connection and shows that it was closed, and loading
/// it again opens a new tab. A closed tab that connects again (it missed the message) is told again. Both are kept in memory, a day at most.
/// </remarks>
public sealed class OpenTabs(LiveConnections connections, TimeProvider time, ILogger<OpenTabs> logger) : IHostedService
{
    /// <summary>The tab was closed from another one (its own user's, or an admin's): <c>{}</c>.</summary>
    public const string ClosedMessage = "tabClosed";

    /// <summary>How often a change of a tab is told at most: not on every key typed.</summary>
    public static readonly TimeSpan TellChangesEvery = TimeSpan.FromSeconds(5);

    /// <summary>How long a tab's last change, and that it was closed, is kept after it happened.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(1);

    /// <summary>How long a closed page has to stop its connection itself before the server closes it.</summary>
    public static readonly TimeSpan ClosedAfter = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<(string User, Guid Page), DateTimeOffset> _lastChanges = new();
    private readonly ConcurrentDictionary<(string User, Guid Page), DateTimeOffset> _closed = new();
    private readonly Lock _tellLock = new();
    private DateTimeOffset _lastTold = DateTimeOffset.MinValue;
    private ITimer? _tellLater;

    /// <summary>A tab changed something (told at most every <see cref="TellChangesEvery"/>).</summary>
    public event Action? Changed;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        connections.Connected += TellIfClosed;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        connections.Connected -= TellIfClosed;
        lock (_tellLock)
            _tellLater?.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>The tab (the page a request or connection names, null: none) changed something now.</summary>
    public void RecordChange(ClaimsPrincipal user, Guid? page)
    {
        if (page is not { } named || user.FindFirst(UserClaims.UserId)?.Value is not { } userId)
            return;
        DateTimeOffset now = time.GetUtcNow();
        _lastChanges[(userId, named)] = now;
        Forget(_lastChanges, now);
        TellChanged(now);
    }

    public DateTimeOffset? LastChangeOf(string userId, Guid page)
        => _lastChanges.TryGetValue((userId, page), out DateTimeOffset at) ? at : null;

    /// <summary>
    /// Closes the user's tab, if the connection's user may: their own, or an admin. Every connection of it is told, and closed a moment later
    /// unless the page stopped it itself. False if it may not.
    /// </summary>
    public async Task<bool> CloseAsync(LiveConnection by, string userId, Guid page)
    {
        if (by.UserId != userId && !by.User.IsInRole(AppAccess.AdminRole))
            return false;
        DateTimeOffset now = time.GetUtcNow();
        _closed[(userId, page)] = now;
        Forget(_closed, now);
        foreach (LiveConnection connection in connections.Open.Where(connection => connection.UserId == userId && connection.PageId == page))
            await TellClosedAsync(connection);
        return true;
    }

    private void TellIfClosed(LiveConnection connection)
    {
        if (connection.UserId is { } userId && connection.PageId is { } page && _closed.ContainsKey((userId, page)))
            _ = TellClosedAsync(connection);
    }

    // (Closed by the server only after a moment: closing it at once could cut off the message, and the page would connect again)
    private async Task TellClosedAsync(LiveConnection connection)
    {
        try
        {
            await connections.SendAsync(connection, ClosedMessage, new { });
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell a page that it was closed");
        }
        _ = Task.Delay(ClosedAfter, time).ContinueWith(_ => connection.Close(), TaskScheduler.Default);
    }

    // At most every so often; a change within that is told once it is over
    private void TellChanged(DateTimeOffset now)
    {
        lock (_tellLock)
        {
            TimeSpan since = now - _lastTold;
            if (since < TellChangesEvery)
            {
                _tellLater ??= time.CreateTimer(_ => TellNow(), null, TellChangesEvery - since, Timeout.InfiniteTimeSpan);
                return;
            }
            _lastTold = now;
        }
        Raise();
    }

    private void TellNow()
    {
        lock (_tellLock)
        {
            _tellLater?.Dispose();
            _tellLater = null;
            _lastTold = time.GetUtcNow();
        }
        Raise();
    }

    private void Raise()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell the pages that a tab changed something");
        }
    }

    private static void Forget(ConcurrentDictionary<(string User, Guid Page), DateTimeOffset> kept, DateTimeOffset now)
    {
        foreach (KeyValuePair<(string User, Guid Page), DateTimeOffset> entry in kept)
        {
            if (now - entry.Value > KeptFor)
                _ = kept.TryRemove(entry);
        }
    }
}
