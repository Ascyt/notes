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

    /// <summary>Sends the message to the page of the connection. A connection that closed meanwhile gets nothing, which is no error.</summary>
    public Task SendAsync(LiveConnection connection, string message, object? data, CancellationToken cancellation = default)
        => hub.Clients.Client(connection.Id).SendAsync(message, data, cancellation);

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
