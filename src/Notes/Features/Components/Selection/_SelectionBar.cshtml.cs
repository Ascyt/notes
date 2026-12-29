using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Selection;

public class _SelectionBar : PageModel
{
    /// <summary>The styles and the script of the selection, by their paths in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Components/Selection/_SelectionBar.css";
    public const string Script = "Features/Components/Selection/_SelectionBar.js";

    /// <summary>Dragging over the rows to select them (selection-drag.ts), which <see cref="Script"/> uses.</summary>
    public const string DragScript = "Features/Components/Selection/selection-drag.js";

    /// <summary>Path of the directory being viewed, as the listing names it ("" for the root). Copying or moving puts things into it.</summary>
    public string DirectoryPath { get; init; } = "";

    /// <summary>The selection when the page is made.</summary>
    public SelectionSnapshot Selection { get; init; } = SelectionSnapshot.Empty;

    /// <summary>What the selected entries are like for this browser now (locked, zipped, ...).</summary>
    public SelectionStatus Status { get; init; } = SelectionStatus.None;

    /// <summary>Why nothing can be copied or moved into the directory, or null if it can.</summary>
    public string? CreateDeniedReason { get; init; }

    /// <summary>Whether redirects can be copied or moved into the directory for everyone, and not only for the user.</summary>
    public bool CanAddRedirectsForEveryone { get; init; }

    /// <summary>Why redirects can't be copied or moved into the directory for the user alone, or null if they can.</summary>
    public string? RedirectsForMeDeniedReason { get; init; }
}
