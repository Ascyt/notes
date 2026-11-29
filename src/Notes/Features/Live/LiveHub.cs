using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Net.Http.Headers;
using Notes.Features.Passwords;

namespace Notes.Features.Live;

/// <summary>
/// The live connection of a page (SignalR, over a WebSocket where possible): what the server tells the pages as it happens, so that they never ask again
/// and again (docs/development/live-connection.md). Only logged-in users connect (<see cref="LiveServices.MapLive"/>); the features send
/// through <see cref="LiveConnections"/>.
/// </summary>
public sealed class LiveHub(LiveConnections connections, PasswordUnlocks unlocks, TimeProvider time) : Hub
{
    /// <summary>Its name among the addresses of the app (<c>/_/Live</c> by default).</summary>
    public const string AddressName = "Live";

    /// <summary>
    /// The shortest a connection stays open before it is closed for its session to be checked again: a session whose token Keycloak can't
    /// renew right now (it is down) is kept for a while without one, and its page shouldn't connect again and again meanwhile.
    /// </summary>
    private static readonly TimeSpan ShortestLifetime = TimeSpan.FromMinutes(1);

    public override async Task OnConnectedAsync()
    {
        HubCallerContext context = Context;
        // The browser sends the session cookie along to a connection that a page of another site opens, too: only the app's own pages connect
        if (context.GetHttpContext() is not { } http || !IsFromTheSameSite(http.Request))
        {
            context.Abort();
            return;
        }

        await CloseOnceTheSessionIsDueForCheckingAsync(http, context);
        Guid? page = Guid.TryParse(http.Request.Query[LiveConnection.PageParameter].ToString(), out Guid named) ? named : null;
        connections.Add(new LiveConnection(context.ConnectionId, context.User!, unlocks.ForLater(http), context.Abort, page));
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue(typeof(ITimer), out object? timer))
            ((ITimer)timer!).Dispose();
        connections.Remove(Context.ConnectionId);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Whether the request that opens the connection comes from a page of this host (its <c>Origin</c>), or from no page at all (a program,
    /// which brings no cookie of a browser along). Host names only: a port that a proxy in front of the app changes doesn't matter.
    /// </summary>
    public static bool IsFromTheSameSite(HttpRequest request)
    {
        string? origin = request.Headers[HeaderNames.Origin];
        if (string.IsNullOrEmpty(origin))
            return true;
        return Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri)
               && string.Equals(uri.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The session is checked (and renewed) by the requests that come with it, and a connection is only one request: it is closed once the
    /// access token runs out, and the page connects again, with a request that checks it (see <see cref="Auth.SessionRefresh"/>).
    /// </summary>
    private async Task CloseOnceTheSessionIsDueForCheckingAsync(HttpContext http, HubCallerContext context)
    {
        // (Sessions that aren't Keycloak's, as in the tests, have no token)
        if (!DateTimeOffset.TryParse(await http.GetTokenAsync("expires_at"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
            out DateTimeOffset expiresAt))
            return;
        TimeSpan lifetime = expiresAt - time.GetUtcNow();
        context.Items[typeof(ITimer)] = time.CreateTimer(_ => context.Abort(), null,
            lifetime > ShortestLifetime ? lifetime : ShortestLifetime, Timeout.InfiniteTimeSpan);
    }
}
