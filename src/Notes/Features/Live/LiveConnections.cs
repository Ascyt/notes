using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Notes.Features.Live;

/// <summary>
/// The live connections that are open now, in memory (one instance of the app only, like the selections), and what the features send through
/// them. A feature that tells the pages about something sends it to each connection whose user may know of it, as a message of its own name
/// (<see cref="SendAsync"/>), which the page's script listens to with <c>live.on(name, …)</c> (live.ts).
/// </summary>
public sealed class LiveConnections(IHubContext<LiveHub> hub, ILogger<LiveConnections> logger)
{
    private readonly ConcurrentDictionary<string, LiveConnection> _open = new();

    /// <summary>A page connected (also again, after its connection was lost): what it is told of, it gets told as it is now.</summary>
    public event Action<LiveConnection>? Connected;

    /// <summary>A page closed its connection, or lost it.</summary>
    public event Action<LiveConnection>? Disconnected;

    public IReadOnlyCollection<LiveConnection> Open => [.. _open.Values];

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

    internal void Remove(string id)
    {
        if (_open.TryRemove(id, out LiveConnection? connection))
            Tell(Disconnected, connection);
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
