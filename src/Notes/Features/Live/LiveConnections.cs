using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Notes.Features.Live;

/// <summary>
/// The live connections that are open now, in memory (one instance of the app only, like the selections), and what the features send through
/// them. A feature that tells the pages about something sends it to each connection whose user may know of it, as a message of its own name
/// (<see cref="SendAsync"/>), which the page's script listens to with <c>live.on(name, …)</c> (live.ts).
/// </summary>
public sealed class LiveConnections(IHubContext<LiveHub> hub, TimeProvider time, ILogger<LiveConnections> logger)
{
    /// <summary>
    /// How long a page whose connection was lost, and that connects again on its own, still counts as open (<see cref="Listed"/>): the server
    /// closes each connection now and then to check its session again (<see cref="LiveHub"/>), and the page is back a moment later. By the
    /// app's clock.
    /// </summary>
    public static readonly TimeSpan ReconnectGrace = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<string, LiveConnection> _open = new();

    // Connections lost that their page makes again, until when they are waited for
    private readonly ConcurrentDictionary<string, (LiveConnection Connection, DateTimeOffset Until)> _reconnecting = new();

    /// <summary>A page connected (also again, after its connection was lost): what it is told of, it gets told as it is now.</summary>
    public event Action<LiveConnection>? Connected;

    /// <summary>A page closed its connection, or lost it.</summary>
    public event Action<LiveConnection>? Disconnected;

    public IReadOnlyCollection<LiveConnection> Open => [.. _open.Values];

    /// <summary>
    /// The connections that are open, and those lost within <see cref="ReconnectGrace"/> whose page will connect again and hasn't yet: for
    /// what lists the pages (the open tabs, who else is here), which would otherwise show a page go and come back each time it reconnects.
    /// </summary>
    public IReadOnlyCollection<LiveConnection> Listed
    {
        get
        {
            List<LiveConnection> open = [.. _open.Values];
            DateTimeOffset now = time.GetUtcNow();
            HashSet<Guid?> openPages = [.. open.Select(connection => connection.PageId)];
            return [.. open, .. _reconnecting.Values
                .Where(lost => lost.Until > now && !openPages.Contains(lost.Connection.PageId))
                .Select(lost => lost.Connection)
                .DistinctBy(connection => connection.PageId)];
        }
    }

    /// <summary>
    /// <see cref="ReconnectGrace"/> passed for a connection that was lost (<see cref="Listed"/> no longer has it, unless its page is back).
    /// </summary>
    public event Action? ReconnectWaitEnded;

    /// <summary>The open connection of that id, or null.</summary>
    public LiveConnection? Find(string id) => _open.GetValueOrDefault(id);

    /// <summary>
    /// How long a page has to take a message. One that doesn't (a tab that hangs, a connection whose way back is stuck while the page still
    /// pings) would hold up whoever sends, and whatever that holds meanwhile (the gate of a file edited live), for as long as it stays.
    /// (Settable for the tests.)
    /// </summary>
    public TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Sends the message to the page of the connection. A connection that closed meanwhile gets nothing, which is no error. One that doesn't
    /// take it within <see cref="SendTimeout"/> is closed (the page connects again, and is told what is current) and a
    /// <see cref="TimeoutException"/> thrown.
    /// </summary>
    public async Task SendAsync(LiveConnection connection, string message, object? data, CancellationToken cancellation = default)
    {
        // (By the real clock: it is about the network, not the app's time)
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(SendTimeout);
        try
        {
            await hub.Clients.Client(connection.Id).SendAsync(message, data, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellation.IsCancellationRequested)
        {
            logger.LogWarning("A page didn't take the live message '{message}' within {seconds} s: its connection is closed", message,
                SendTimeout.TotalSeconds);
            connection.Close();
            throw new TimeoutException($"The page didn't take '{message}' in time.");
        }
    }

    /// <summary>Closes every connection (the kill switch was pulled): the pages try again, which is refused.</summary>
    public void CloseAll()
    {
        foreach (LiveConnection connection in _open.Values)
            connection.Close();
    }

    internal void Add(LiveConnection connection)
    {
        _open[connection.Id] = connection;
        Tell(Connected, connection);
    }

    /// <param name="comesBack">Whether its page connects again on its own (it wasn't closed by the page, nor for good by the server).</param>
    internal void Remove(string id, bool comesBack = false)
    {
        if (!_open.TryRemove(id, out LiveConnection? connection))
            return;
        if (comesBack && connection.PageId is not null)
        {
            _reconnecting[id] = (connection, time.GetUtcNow() + ReconnectGrace);
            ITimer? timer = null;
            timer = time.CreateTimer(state =>
            {
                timer?.Dispose();
                _ = _reconnecting.TryRemove(id, out _);
                TellWaitEnded();
            }, null, ReconnectGrace, Timeout.InfiniteTimeSpan);
        }
        Tell(Disconnected, connection);
    }

    private void TellWaitEnded()
    {
        try
        {
            ReconnectWaitEnded?.Invoke();
        }
        catch (Exception e)
        {
            logger.LogError(e, "A feature failed once a lost live connection was no longer waited for");
        }
    }

    // One feature that fails doesn't keep the others from hearing of it, nor the connection from opening or closing
    private void Tell(Action<LiveConnection>? listeners, LiveConnection connection)
    {
        foreach (Action<LiveConnection> listener in listeners?.GetInvocationList().Cast<Action<LiveConnection>>() ?? [])
        {
            try
            {
                listener(connection);
            }
            catch (Exception e)
            {
                logger.LogError(e, "A feature failed on a live connection that opened or closed");
            }
        }
    }
}
