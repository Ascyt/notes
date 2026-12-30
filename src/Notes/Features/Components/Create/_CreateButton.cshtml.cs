using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Create;

public class _CreateButton : PageModel
{
    /// <summary>Whether the button creates a file (otherwise a subdirectory).</summary>
    public bool IsFile { get; init; }

    /// <summary>Whether the file is an item of a list, and called so: a button that stands out, above the table.</summary>
    public bool IsItem { get; init; }

    /// <summary>Whether other entries are above the button of an item, which it is kept apart from.</summary>
    public bool IsBelowOthers { get; init; }

    /// <summary>Why nothing can be created here, or null if it can.</summary>
    public string? DisabledReason { get; init; }

    /// <summary>Whether it says what it adds next to its icon: it is then all there is of an empty group, which has no header.</summary>
    public bool ShowsLabel { get; init; }
}
