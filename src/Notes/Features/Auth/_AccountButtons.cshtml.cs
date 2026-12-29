using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Auth;

/// <summary>
/// The icon buttons next to the account: that preferences are disabled, locking what is unlocked, zipping what is unzipped, the storage
/// operations that run, the open tabs and the kill switch. Small enough to stay outside the collapsed menu on a phone.
/// </summary>
public class _AccountButtons : PageModel
{
    public bool IsAuthenticated { get; init; }

    /// <summary>Whether the user has disabled their preferences, which is said on every page, as they may wonder why nothing they set counts.</summary>
    public bool ArePreferencesDisabled { get; init; }

    /// <summary>Whether a storage operation that the user may see runs now (the button of their list shows, see _Operations).</summary>
    public bool HasOperations { get; init; }

    /// <summary>Whether an archived folder that the user may read needs attention (the button shows then too, with a mark).</summary>
    public bool HasProblems { get; init; }

    /// <summary>Whether storage operations are switched off (the button shows then too, with a mark).</summary>
    public bool AreOperationsSwitchedOff { get; init; }

    /// <summary>Gets the kill switch.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>Whether the browser has anything unlocked (see <see cref="Passwords.PasswordUnlocks"/>), which the lock button locks again.</summary>
    public bool HasUnlocked { get; init; }

    /// <summary>
    /// Whether an archived folder that the user may open is unzipped now, which the archive button zips at once (see
    /// <see cref="ZippedFolders.ZipHandler"/>). The lock button goes first: this one is shown only while nothing is unlocked.
    /// </summary>
    public bool HasZippable { get; init; }
}
