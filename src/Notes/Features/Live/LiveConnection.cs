using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Passwords;

namespace Notes.Features.Live;

/// <summary>
/// One open live connection (<see cref="LiveHub"/>): a page of a logged-in user, from when it connected until it closes. Each page that is open
/// has one of its own.
/// </summary>
/// <remarks>
/// The user is who they were when it connected. A connection doesn't outlive the access token of its session (<see cref="LiveHub"/> closes it
/// then, and the page connects again), so a change made in Keycloak reaches it as it reaches every request (see <see cref="SessionRefresh"/>).
/// </remarks>
public sealed class LiveConnection(string id, ClaimsPrincipal user, Func<Protection, bool> unlocks, Action close, Guid? pageId = null,
    string? entryPath = null, DateTimeOffset? openedAt = null, string? ipAddress = null, Guid? tabId = null)
{
    /// <summary>The query parameter with which a page says when it was loaded (milliseconds since 1970, UTC).</summary>
    public const string OpenedParameter = "opened";
    /// <summary>
    /// The header with which a request of a page's scripts names the page (<see cref="PageId"/>), for work that is kept while the page is
    /// open (an archive being made).
    /// </summary>
    public const string PageHeader = "X-Notes-Page";

    /// <summary>The query parameter with which a page names itself when it connects.</summary>
    public const string PageParameter = "page";

    /// <summary>The query parameter with which a page names the entry it has open when it connects.</summary>
    public const string PathParameter = "path";

    /// <summary>The query parameter with which a page names the tab it is in.</summary>
    public const string TabParameter = "tab";

    /// <summary>Longer than any path the notes have: a page that names a longer one names none.</summary>
    public const int MaxPathLength = 4096;

    public string Id { get; } = id;

    /// <summary>
    /// The random id the page chose when it was loaded (null if it named none): the same for all its connections, also after one was lost or
    /// closed. It is the page's own word, so it only counts together with the user.
    /// </summary>
    public Guid? PageId { get; } = pageId;

    /// <summary>
    /// The random id of the tab the page is in, the same for each page the tab goes to; that of the page where the browser keeps none. The
    /// page's own word, as <see cref="PageId"/>.
    /// </summary>
    public Guid? TabId { get; } = tabId ?? pageId;

    /// <summary>
    /// The virtual path of the entry the page has open (without slashes at either end, "" for the root), or null for a page that isn't one of
    /// an entry (the app's own). The page's own word, which says nothing about what it may see: it only chooses among what the user may know.
    /// </summary>
    public string? EntryPath { get; } = entryPath;

    /// <summary>
    /// When the page was loaded (null if it said nothing usable), which stays the same for all its connections. The page's own word: it is only
    /// shown (the list of open tabs) and ordered by (what was recently opened).
    /// </summary>
    public DateTimeOffset? OpenedAt { get; } = openedAt;

    /// <summary>Where the connection comes from (as the proxy in front of the app says, see Program.cs), for the list of open tabs.</summary>
    public string? IpAddress { get; } = ipAddress;

    /// <summary>The page that a request names (<see cref="PageHeader"/>), or null.</summary>
    public static Guid? PageOf(HttpRequest request)
        => Guid.TryParse(request.Headers[PageHeader].ToString(), out Guid page) ? page : null;

    public ClaimsPrincipal User { get; } = user;

    public string? UserId => User.FindFirst(UserClaims.UserId)?.Value;

    /// <summary>
    /// What the browser of the page has unlocked, as it is when asked: for the access checks of what is sent to it, which run outside of a
    /// request (<see cref="PasswordLocks.WithUnlocks"/>).
    /// </summary>
    public Func<Protection, bool> Unlocks { get; } = unlocks;

    /// <summary>Closes it from the server's side. The page connects again on its own, which checks its session again.</summary>
    public void Close() => close();
}
