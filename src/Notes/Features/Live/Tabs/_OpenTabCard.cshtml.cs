using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Live.Tabs;

/// <summary>One tab in the list of open tabs (<see cref="_OpenTabsModal"/>).</summary>
public class _OpenTabCard : PageModel
{
    /// <summary>Whose it is. (Not the viewer, whom <see cref="PageModel.User"/> would be.)</summary>
    public new required TabsOfUser User { get; init; }

    public required OpenTab Tab { get; init; }
}
