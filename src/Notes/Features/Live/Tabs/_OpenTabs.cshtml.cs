using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Live.Tabs;

/// <summary>
/// The dialog of the open tabs (opened by the button in the navbar), on every page of who is logged in: an admin's lists every user's tabs,
/// anyone else's their own. Also what covers a tab that was closed from another one.
/// </summary>
public class _OpenTabs : PageModel
{
    public const string Script = "Features/Live/Tabs/_OpenTabs.js";
    public const string Styles = "Features/Live/Tabs/_OpenTabs.css";
}
