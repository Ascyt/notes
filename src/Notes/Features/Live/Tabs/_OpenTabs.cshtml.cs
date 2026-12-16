using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Live.Tabs;

/// <summary>
/// What follows the open tabs, on every page of who is logged in: the button in the navbar, which opens their list
/// (<see cref="_OpenTabsModal"/>), who else has the entry open, and what covers a tab that was closed from another one.
/// </summary>
public class _OpenTabs : PageModel
{
    public const string Script = "Features/Live/Tabs/_OpenTabs.js";
    public const string Styles = "Features/Live/Tabs/_OpenTabs.css";
}
