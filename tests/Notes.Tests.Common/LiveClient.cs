using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Addresses;
using Notes.Features.Live;

namespace Notes.Tests.Common;

/// <summary>
/// The live connection of a page (LiveHub) of one of the <see cref="Users"/>, over a WebSocket of the test server, as live.ts makes it. It
/// keeps the last message of each name that the server sent.
/// </summary>
public sealed class LiveClient : IAsyncDisposable
{
    private readonly HubConnection _connection;
    private readonly Dictionary<string, JsonElement> _latest = [];
    private readonly Dictionary<string, List<JsonElement>> _all = [];
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private System.Net.WebSockets.WebSocket? _socket;

    private LiveClient(HubConnection connection, Guid pageId)
    {
        _connection = connection;
        PageId = pageId;
        _connection.Closed += error =>
        {
            _ = _closed.TrySetResult();
            return Task.CompletedTask;
        };
    }

    /// <summary>The id the page names itself with (<see cref="LiveConnection.PageId"/>), for <see cref="LiveConnection.PageHeader"/>.</summary>
    public Guid PageId { get; }

    /// <summary>The header with which a request names this page.</summary>
    public Dictionary<string, string> PageHeaders => new() { [LiveConnection.PageHeader] = PageId.ToString() };

    /// <summary>
    /// Connects as the user, from a page of <paramref name="origin"/> (none: a program, not a page). Throws what SignalR throws when it is
    /// refused (an <see cref="HttpRequestException"/> with the status code).
    /// </summary>
    /// <param name="listenTo">The names of the messages to keep.</param>
    /// <param name="longPolling">Over SignalR's last fallback, as a page connects where no WebSocket can be had, instead of a WebSocket.</param>
    /// <param name="entryPath">The entry the page has open (a virtual path), as the page of an entry says; none for an app's page.</param>
    /// <param name="pageId">The id of the page: one of an earlier connection, as a page does that connects again.</param>
    /// <param name="openedAt">When the page says it was loaded (none: it doesn't say).</param>
    /// <param name="tabId">The id of the tab the page is in (none: it doesn't say).</param>
    /// <param name="cookie">A cookie the browser has ("name=value"), as of an unlock.</param>
    public static async Task<LiveClient> ConnectAsync(NotesAppFactory app, TestUser user, string[] listenTo, CancellationToken cancellation,
        string? origin = null, bool longPolling = false, string? entryPath = null, Guid? pageId = null, DateTimeOffset? openedAt = null,
        Guid? tabId = null, string? cookie = null)
    {
        string? header = user.ToHeader();
        pageId ??= Guid.NewGuid();
        Uri address = new(app.Server.BaseAddress, app.Services.GetRequiredService<AppAddresses>().Of(LiveHub.AddressName).TrimStart('/')
            + "?" + LiveConnection.PageParameter + "=" + pageId
            + (entryPath is null ? "" : "&" + LiveConnection.PathParameter + "=" + Uri.EscapeDataString(entryPath))
            + (openedAt is null ? "" : "&" + LiveConnection.OpenedParameter + "=" + openedAt.Value.ToUnixTimeMilliseconds())
            + (tabId is null ? "" : "&" + LiveConnection.TabParameter + "=" + tabId));
        LiveClient? live = null;
        HubConnection connection = new HubConnectionBuilder()
            .WithUrl(address, options =>
            {
                options.Transports = longPolling ? HttpTransportType.LongPolling : HttpTransportType.WebSockets;
                options.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                if (header is not null)
                    options.Headers[TestUser.HeaderName] = header;
                if (longPolling && origin is not null)
                    options.Headers["Origin"] = origin;
                options.WebSocketFactory = async (context, connecting) =>
                {
                    var client = app.Server.CreateWebSocketClient();
                    client.ConfigureRequest = request =>
                    {
                        if (header is not null)
                            request.Headers[TestUser.HeaderName] = header;
                        if (cookie is not null)
                            request.Headers.Cookie = cookie;
                        if (origin is not null)
                            request.Headers.Origin = origin;
                    };
                    System.Net.WebSockets.WebSocket socket = await client.ConnectAsync(context.Uri, connecting);
                    live!._socket = socket;
                    return socket;
                };
            })
            .Build();

        live = new(connection, pageId.Value);
        foreach (string message in listenTo)
            _ = connection.On<JsonElement>(message, data =>
            {
                lock (live._latest)
                {
                    live._latest[message] = data;
                    if (!live._all.TryGetValue(message, out List<JsonElement>? all))
                        live._all[message] = all = [];
                    all.Add(data);
                }
            });
        await connection.StartAsync(cancellation);
        return live;
    }

    /// <summary>Whether a message of that name came at all.</summary>
    public bool WasTold(string message)
    {
        lock (_latest)
            return _latest.ContainsKey(message);
    }

    /// <summary>Every message of that name that came, the first first.</summary>
    public List<JsonElement> AllOf(string message)
    {
        lock (_latest)
            return _all.TryGetValue(message, out List<JsonElement>? all) ? [.. all] : [];
    }

    /// <summary>Loses the connection without closing it, as a page does whose network goes away (over a WebSocket only).</summary>
    public void LoseConnection() => _socket?.Abort();

    /// <summary>Calls a method of the hub, as a page's script does with live.invoke.</summary>
    public Task<JsonElement> InvokeAsync(string method, object?[] args, CancellationToken cancellation)
        => _connection.InvokeCoreAsync<JsonElement>(method, args, cancellation);

    /// <summary>Completes once the server closed the connection.</summary>
    public Task Closed => _closed.Task;

    /// <summary>
    /// Waits until the last message of that name is one the condition holds for, and returns it. <paramref name="meanwhile"/> runs while it waits
    /// (to move the app's clock, say).
    /// </summary>
    public async Task<JsonElement> WaitForAsync(string message, Func<JsonElement, bool> condition, CancellationToken cancellation,
        Action? meanwhile = null)
    {
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            lock (_latest)
            {
                if (_latest.TryGetValue(message, out JsonElement latest) && condition(latest))
                    return latest;
            }

            if (DateTime.UtcNow > end)
                throw new TimeoutException($"No message '{message}' that the test waits for came");
            meanwhile?.Invoke();
            await Task.Delay(20, cancellation);
        }
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}
