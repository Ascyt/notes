using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Components.Toolbar;

namespace Notes.Features.Editor.EditorToolbar;

/// <summary>The row of icons directly above the editor of a text file, for writing in it.</summary>
public class _EditorToolbar : PageModel
{
    /// <summary>The styles and the script, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Editor/EditorToolbar/_EditorToolbar.css";
    public const string Script = "Features/Editor/EditorToolbar/_EditorToolbar.js";

    /// <summary>Whether it has the markup of Markdown: only for a Markdown file that may be changed.</summary>
    public bool HasMarkdown { get; init; }

    /// <summary>The button that puts an image or another file into a Markdown file, if there is one.</summary>
    public ToolbarButton? InsertMedia { get; init; }

    /// <summary>What there is for every text file, after the markup.</summary>
    public IReadOnlyList<ToolbarButton> Buttons { get; init; } = [];
}

/// <summary>A button of the row that opens a menu of markup.</summary>
public class _MarkdownToolMenu : PageModel
{
    public required string Id { get; init; }
    public required string Icon { get; init; }
    public required string Label { get; init; }

    /// <summary>The shortcut that opens it, with the focus in it.</summary>
    public required string Key { get; init; }
    public required IReadOnlyList<MarkdownTool> Tools { get; init; }
}
