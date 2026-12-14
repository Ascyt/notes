using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Auth;

/// <summary>Who is logged in, with the way to their account page (where logging out is), or logging in. The icon buttons next to it are <see cref="_AccountButtons"/>.</summary>
public class _Account : PageModel
{
    public bool IsAuthenticated { get; init; }

    /// <summary>Gets the admin icon.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>Whether an admin locked the user (see <see cref="Locking.LockedUsers"/>): marked next to their name.</summary>
    public bool IsLocked { get; init; }

    public string UserName { get; init; } = "";

    /// <summary>Local URL the login brings the user back to.</summary>
    public string ReturnUrl { get; init; } = "/";
}
