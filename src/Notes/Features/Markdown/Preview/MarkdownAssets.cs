namespace Notes.Features.Markdown.Preview;

/// <summary>The styles and scripts of rendered Markdown, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
public static class MarkdownAssets
{
    public const string Styles = "Features/Markdown/Preview/markdown.css";

    /// <summary>Only the text on paper: for the page of a file alone, as it leaves out everything else.</summary>
    public const string PrintStyles = "Features/Markdown/Preview/markdown-print.css";

    /// <summary>Math, diagrams, abbreviations and the links to sections.</summary>
    public const string Rendering = "Features/Markdown/Preview/markdown.js";

    /// <summary>The links to the sections of a file, and going to the one the address names.</summary>
    public const string Sections = "Features/Markdown/Preview/markdown-sections.js";

    /// <summary>What is in an entry that the text mentions, in a card next to the mouse.</summary>
    public const string ReferenceCards = "Features/Markdown/Cards/reference-cards.js";

    /// <summary>Saving as PDF through the print dialog.</summary>
    public const string Print = "Features/Markdown/Preview/markdown-print.js";

    /// <summary>The button next to the text that opens the editor where it is written.</summary>
    public const string EditHere = "Features/Markdown/Preview/markdown-edit-here.js";

    /// <summary>Keeping the preview up to date while the file changes (logged-in users only, who have the live connection).</summary>
    public const string Live = "Features/Markdown/Preview/Live/markdown-live.js";

    /// <summary>Showing what isn't saved, in a peek opened from the editor.</summary>
    public const string Unsaved = "Features/Markdown/Preview/markdown-unsaved.js";

    /// <summary>What comes before each block at the top of the preview, for the live preview to tell them apart (markdown-live.ts).</summary>
    public const string BlockMarker = "<!--block-->";

    /// <summary>Where the preview opens: the place the editor was left at.</summary>
    public const string StartPosition = "Features/Markdown/Preview/markdown-start-position.js";
}
