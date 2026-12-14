using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Net.Http.Headers;
using Notes.Features.Editor.Live;
using Notes.Features.Passwords;
using System.Text.Json;

namespace Notes.Features.Live;

/// <summary>
/// The live connection of a page (SignalR, over a WebSocket where possible): what the server tells the pages as it happens, so that they never ask again
/// and again (docs/development/live-connection.md). Only logged-in users connect (<see cref="LiveServices.MapLive"/>); the features send
/// through <see cref="LiveConnections"/>.
/// </summary>
public sealed class LiveHub(LiveConnections connections, PasswordUnlocks unlocks, LiveDocuments documents, Tabs.OpenTabs openTabs,
    Auth.Locking.LockedUsers lockedUsers, Markdown.Preview.Live.LivePreviews previews, TimeProvider time) : Hub
{
    /// <summary>Its name among the addresses of the app (<c>/_/Live</c> by default).</summary>
    public const string AddressName = "Live";

    /// <summary>
    /// The shortest a connection stays open before it is closed for its session to be checked again: a session whose token Keycloak can't
    /// renew right now (it is down) is kept for a while without one, and its page shouldn't connect again and again meanwhile.
    /// </summary>
    private static readonly TimeSpan ShortestLifetime = TimeSpan.FromMinutes(1);

    // Marks a connection that the server closed for its session to be checked again: its page connects again at once
    private static readonly object ClosedForCheckingKey = new();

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
        string? entry = http.Request.Query.TryGetValue(LiveConnection.PathParameter, out var path) && path.Count == 1
            && path.ToString().Length <= LiveConnection.MaxPathLength ? path.ToString().Trim('/') : null;
        LiveConnection connection = new(context.ConnectionId, context.User!, unlocks.ForLater(http), context.Abort,
            IdIn(http.Request, LiveConnection.PageParameter), entry, OpenedAt(http.Request), http.Connection.RemoteIpAddress?.ToString(),
            IdIn(http.Request, LiveConnection.TabParameter));
        connections.Add(connection);
    }

    /// <summary>The id the page gives in the parameter, or null if it gives none (or something that is none).</summary>
    private static Guid? IdIn(HttpRequest request, string parameter)
        => Guid.TryParse(request.Query[parameter].ToString(), out Guid id) ? id : null;

    /// <summary>When the page says it was loaded, not later than now (it is only shown).</summary>
    private DateTimeOffset? OpenedAt(HttpRequest request)
    {
        if (!long.TryParse(request.Query[LiveConnection.OpenedParameter].ToString(), out long milliseconds))
            return null;
        DateTimeOffset now = time.GetUtcNow();
        try
        {
            DateTimeOffset opened = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
            return opened > now ? now : opened;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue(typeof(ITimer), out object? timer))
            ((ITimer)timer!).Dispose();
        // The page connects again by itself after the server closed it for the check, or after it was lost (an error), but not after it closed
        // it itself (it was left or closed)
        connections.Remove(Context.ConnectionId, comesBack: exception is not null || Context.Items.ContainsKey(ClosedForCheckingKey));
        return Task.CompletedTask;
    }

    // ---- What the page asks (the calls of its scripts)

    /// <summary>Starts editing the file the page has open live, with auto-save (see <see cref="LiveDocuments.JoinAsync"/>).</summary>
    public async Task<object> JoinDocument(int? since)
        => connections.Find(Context.ConnectionId) is { } connection ? await documents.JoinAsync(connection, since) : new { ok = false };

    /// <summary>A change of the page to the file it edits live (see <see cref="LiveDocuments.EditAsync"/>).</summary>
    public async Task<object> EditDocument(long seq, int baseVersion, JsonElement steps)
        => connections.Find(Context.ConnectionId) is { } connection
            ? await documents.EditAsync(connection, seq, baseVersion, steps)
            : new { ok = false, reason = "rejoin" };

    /// <summary>Writes the file the page edits live now (Ctrl+S, see <see cref="LiveDocuments.SaveNowAsync"/>).</summary>
    public async Task<object> SaveDocumentNow()
        => connections.Find(Context.ConnectionId) is { } connection ? await documents.SaveNowAsync(connection) : new { ok = false };

    /// <summary>Where the page's cursors are in the file it edits live (see <see cref="LiveDocuments.MoveCursorAsync"/>).</summary>
    public async Task MoveCursor(int version, JsonElement places)
    {
        if (connections.Find(Context.ConnectionId) is { } connection)
            await documents.MoveCursorAsync(connection, version, places);
    }

    /// <summary>
    /// The page shows the preview of the markdown file it has open, made of the text of <paramref name="version"/>, and is to be kept up to
    /// date (see <see cref="Markdown.Preview.Live.LivePreviews.WatchAsync"/>).
    /// </summary>
    public async Task<object> WatchPreview(uint version)
        => connections.Find(Context.ConnectionId) is { } connection && Context.GetHttpContext() is { } http
            ? await previews.WatchAsync(connection, http.Request.Host.Host, version)
            : new { ok = false };

    /// <summary>
    /// Closes a tab (the list of open tabs): the user's own, or anyone's for an admin (see <see cref="Tabs.OpenTabs.CloseAsync"/>). Answers
    /// <c>{ ok }</c>.
    /// </summary>
    public async Task<object> CloseTab(string userId, Guid page)
        => new { ok = connections.Find(Context.ConnectionId) is { } connection && await openTabs.CloseAsync(connection, userId, page) };

    /// <summary>
    /// Locks or unlocks a user who has a page open (an admin's list of open tabs). Answers <c>{ ok, kept }</c>: <c>ok</c> false if not allowed
    /// (only admins lock, nobody locks an admin) or the user has no page open; <c>kept</c> false if it holds only until the app restarts.
    /// </summary>
    public async Task<object> SetUserLocked(string userId, bool locked)
    {
        // (The user as one of their pages has them: which roles they have is known from there. One that is an admin there counts as one)
        if (connections.Find(Context.ConnectionId) is not { } connection
            || connections.Open.Where(open => open.UserId == userId).OrderByDescending(open => open.User.IsInRole(Auth.AppAccess.AdminRole))
                .FirstOrDefault() is not { } target)
            return new { ok = false, kept = false };
        Auth.Locking.UserLockOutcome outcome = await lockedUsers.SetAsync(connection.User, target.User, locked, Context.ConnectionAborted);
        return new { ok = outcome != Auth.Locking.UserLockOutcome.Refused, kept = outcome == Auth.Locking.UserLockOutcome.Kept };
    }

    /// <summary>The page stops editing the file live (auto-save turned off).</summary>
    public Task LeaveDocument() => documents.LeaveAsync(Context.ConnectionId);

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
        context.Items[typeof(ITimer)] = time.CreateTimer(_ =>
        {
            context.Items[ClosedForCheckingKey] = true;
            context.Abort();
        }, null,
            lifetime > ShortestLifetime ? lifetime : ShortestLifetime, Timeout.InfiniteTimeSpan);
    }
}
