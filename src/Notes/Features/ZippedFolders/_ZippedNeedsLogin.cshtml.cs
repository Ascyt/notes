using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// The page of an entry in an archived folder that is zipped, for someone who isn't logged in: unzipping it is work, which they don't start
/// (<see cref="ArchiveGate"/>), so it names the folder and links to the login.
/// </summary>
public class _ZippedNeedsLogin : PageModel
{
    /// <summary>The virtual path of the archived folder, as the user sees it.</summary>
    public string Display { get; init; } = "";

    /// <summary>Where the login leads back to: the address that was asked for.</summary>
    public string ReturnUrl { get; init; } = "/";
}
