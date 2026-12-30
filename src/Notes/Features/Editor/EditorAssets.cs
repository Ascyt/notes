namespace Notes.Features.Editor;

/// <summary>
/// The scripts of the editors, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>): the code editor (Monaco)
/// that the page of a file, the configuration page and the changes of a commit share, and what the page of a file adds to it.
/// </summary>
public static class EditorAssets
{
    /// <summary>The code editor, its zoom and the shortcuts it leaves to the page.</summary>
    public const string Editor = "Features/Editor/editor.js";

    /// <summary>Where the editor opens in a file: the place the preview was opened from.</summary>
    public const string StartPosition = "Features/Editor/editor-start-position.js";

    /// <summary>The address of such a place, for the pages that lead to it.</summary>
    public const string Place = "Features/Editor/editor-place.js";

    /// <summary>CodeMirror, which the simple editor is made with (bundled by build-bundles.mjs).</summary>
    public const string CodeMirror = "Features/Editor/Simple/codemirror.js";

    /// <summary>The simple editor of the page of a file, for phones.</summary>
    public const string SimpleEditor = "Features/Editor/Simple/simple-editor.js";

    /// <summary>Tab and Shift+Tab, and the indent buttons, in the simple editor.</summary>
    public const string TextIndent = "Features/Editor/Simple/text-indent.js";

    /// <summary>Lists in Markdown carried on with Enter.</summary>
    public const string MarkdownLists = "Features/Editor/markdown-lists.js";

    /// <summary>The editor of a file that is shown (code or simple), for what changes the text of both in the same way.</summary>
    public const string ShownEditor = "Features/Editor/shown-editor.js";

    /// <summary>What is where in the text of a Markdown file, for the scripts that change its markup (in this order).</summary>
    public const string MarkdownStructure = "Features/Editor/MarkdownMarkup/markdown-structure.js";

    /// <summary>Bold, italic and the other marks around text, switched on and off.</summary>
    public const string MarkdownMarks = "Features/Editor/MarkdownMarkup/markdown-marks.js";

    /// <summary>Headings, lists, quotes and code blocks, switched on and off.</summary>
    public const string MarkdownLines = "Features/Editor/MarkdownMarkup/markdown-lines.js";

    /// <summary>Links, and what the Insert menu writes.</summary>
    public const string MarkdownInsert = "Features/Editor/MarkdownMarkup/markdown-insert.js";

    /// <summary>The boxes of the code editor: what is left to fill in of written markup.</summary>
    public const string MarkdownBoxes = "Features/Editor/MarkdownMarkup/markdown-boxes.js";

    /// <summary>What folds in a Markdown file.</summary>
    public const string MarkdownFolding = "Features/Editor/MarkdownMarkup/markdown-folding.js";

    /// <summary>The colors of lists that count by themselves, in the code editor.</summary>
    public const string MarkdownHighlighting = "Features/Editor/MarkdownMarkup/markdown-highlighting.js";

    /// <summary>The colors of references, in both editors.</summary>
    public const string References = "Features/Markdown/References/InEditor/editor-references.js";

    /// <summary>What the code editor suggests while a reference is typed.</summary>
    public const string ReferenceSuggestions = "Features/Markdown/References/InEditor/reference-suggestions.js";

    /// <summary>Folding in the code editor: the part the cursor is in, or everything.</summary>
    public const string Folding = "Features/Editor/editor-folding.js";

    /// <summary>Back and forward through the places the cursor of the code editor was at (Alt+Left/Right, the mouse's side buttons).</summary>
    public const string CursorHistory = "Features/Editor/editor-cursor-history.js";

    /// <summary>Changes of a text, and how two made at the same time are merged (for editing live, with auto-save).</summary>
    public const string TextOperation = "Features/Editor/Live/text-operation.js";

    /// <summary>Editing a file live, with auto-save: the page's side of <see cref="Live.LiveDocuments"/>.</summary>
    public const string LiveEditing = "Features/Editor/Live/live-editing.js";

    /// <summary>The colors of the users who edit a file live.</summary>
    public const string UserColors = "Features/Editor/Live/user-colors.js";

    /// <summary>The cursors of the other pages that edit a file live, in the code editor.</summary>
    public const string RemoteCursors = "Features/Editor/Live/remote-cursors.js";

    /// <summary>The same in the simple editor.</summary>
    public const string SimpleRemoteCursors = "Features/Editor/Live/remote-cursors-simple.js";

    /// <summary>Ctrl+G of the code editor, which also goes a number of lines up or down.</summary>
    public const string GoToLine = "Features/Editor/editor-go-to-line.js";
}
