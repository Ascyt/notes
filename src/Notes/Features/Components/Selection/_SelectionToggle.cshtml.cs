using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Selection;

/// <summary>
/// What the box of an open file in the toolbar (<see cref="Toolbar.ToolbarButtons.SelectEntry"/>) needs to select or unselect it: its path
/// and the texts of the button, for its script.
/// </summary>
public class _SelectionToggle : PageModel
{
    public const string Script = "Features/Components/Selection/selection-toggle.js";

    /// <summary>The path of the file, as the selection names it.</summary>
    public string VirtualPath { get; init; } = "";
}
