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
public sealed class LiveConnection(string id, ClaimsPrincipal user, Func<Protection, bool> unlocks, Action close, Guid? pageId = null)
{
    /// <summary>
    /// The header with which a request of a page's scripts names the page (<see cref="PageId"/>), for work that is kept while the page is
    /// open (an archive being made).
    /// </summary>
    public const string PageHeader = "X-Notes-Page";

    /// <summary>The query parameter with which a page names itself when it connects.</summary>
    public const string PageParameter = "page";

    public string Id { get; } = id;

    /// <summary>
    /// The random id the page chose when it was loaded (null if it named none): the same for all its connections, also after one was lost or
    /// closed. It is the page's own word, so it only counts together with the user.
    /// </summary>
    public Guid? PageId { get; } = pageId;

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
