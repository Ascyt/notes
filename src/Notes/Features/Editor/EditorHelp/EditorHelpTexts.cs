namespace Notes.Features.Editor.EditorHelp;

/// <summary>Where something of the help is true.</summary>
[Flags]
public enum HelpFor
{
    CodeEditor = 1,
    SimpleEditor = 2,
    BothEditors = CodeEditor | SimpleEditor,
    /// <summary>Only in a file that may be changed.</summary>
    Writing = 4,
    /// <summary>Only in a Markdown file.</summary>
    Markdown = 8
}

/// <summary>Something the editor can do.</summary>
/// <param name="Keys">What to press for it; several are ways to do the same.</param>
public sealed record EditorHelpEntry(HelpFor For, string Does, params string[] Keys);

/// <summary>What the editor can do for one purpose.</summary>
public sealed record EditorHelpSection(string Title, IReadOnlyList<EditorHelpEntry> Entries);

/// <summary>
/// The help of the editor: what it can do, sorted by what it is for. A site with texts of its own derives from this class and registers it in
/// place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class EditorHelpTexts
{
    public virtual string CodeEditorTitle => "The code editor";
    public virtual string SimpleEditorTitle => "The simple editor";
    public virtual string Close => "Close";

    public virtual IReadOnlyList<EditorHelpSection> Sections =>
    [
        new("Writing",
        [
            new(HelpFor.BothEditors | HelpFor.Writing, "Undo", "Ctrl+Z"),
            new(HelpFor.BothEditors | HelpFor.Writing, "Redo", "Ctrl+Y"),
            new(HelpFor.BothEditors | HelpFor.Writing, "Save now", "Ctrl+S"),
            new(HelpFor.BothEditors | HelpFor.Writing | HelpFor.Markdown, "Go on with a list; on an empty item, end it", "Enter"),
            new(HelpFor.BothEditors | HelpFor.Writing | HelpFor.Markdown, "Line break without a new item", "Shift+Enter"),
            new(HelpFor.BothEditors | HelpFor.Writing | HelpFor.Markdown, "Indent a list item, or take its indent back", "Tab", "Shift+Tab"),
            new(HelpFor.CodeEditor | HelpFor.Writing | HelpFor.Markdown, "Leave a box, or go on to the next part to fill in", "Tab"),
            new(HelpFor.BothEditors | HelpFor.Writing, "Indent the lines, or take their indent back", "Ctrl+]", "Ctrl+["),
            new(HelpFor.CodeEditor | HelpFor.Writing, "Cut or copy the line, with nothing selected", "Ctrl+X", "Ctrl+C"),
            new(HelpFor.CodeEditor | HelpFor.Writing, "Move the line up or down", "Alt+↑", "Alt+↓"),
            new(HelpFor.CodeEditor | HelpFor.Writing, "Copy the line up or down", "Alt+Shift+↑", "Alt+Shift+↓"),
            new(HelpFor.CodeEditor | HelpFor.Writing, "Delete the line", "Ctrl+Shift+K"),
            new(HelpFor.CodeEditor | HelpFor.Writing, "New line below or above", "Ctrl+Enter", "Ctrl+Shift+Enter"),
            new(HelpFor.CodeEditor | HelpFor.Writing, "Show suggestions", "Ctrl+Space")
        ]),
        new("Moving",
        [
            new(HelpFor.BothEditors, "Word by word", "Ctrl+←", "Ctrl+→"),
            new(HelpFor.BothEditors, "Start or end of the file", "Ctrl+Home", "Ctrl+End"),
            new(HelpFor.CodeEditor, "Go to a line, or a number of lines down (+5) or up (-5)", "Ctrl+G"),
            new(HelpFor.CodeEditor, "Back and forward through the places the cursor was at", "Alt+←", "Alt+→"),
            new(HelpFor.BothEditors, "Into the editor, and out of it", "Enter", "Escape")
        ]),
        new("Selecting",
        [
            new(HelpFor.BothEditors, "Everything", "Ctrl+A"),
            new(HelpFor.CodeEditor, "The line, then the next ones", "Ctrl+L"),
            new(HelpFor.CodeEditor, "More or less around the cursor", "Alt+Shift+→", "Alt+Shift+←"),
            new(HelpFor.CodeEditor, "A rectangle of the text", "Alt+Shift+drag")
        ]),
        new("Searching",
        [
            new(HelpFor.CodeEditor, "Search", "Ctrl+F"),
            new(HelpFor.CodeEditor | HelpFor.Writing, "Search and replace", "Ctrl+H"),
            new(HelpFor.CodeEditor, "Next or previous match", "F3", "Shift+F3")
        ]),
        new("Several cursors",
        [
            new(HelpFor.CodeEditor, "Another cursor", "Alt+click"),
            new(HelpFor.CodeEditor, "Another cursor above or below", "Ctrl+Alt+↑", "Ctrl+Alt+↓"),
            new(HelpFor.CodeEditor, "Select the next place with the same text", "Ctrl+D"),
            new(HelpFor.CodeEditor, "Select all places with the same text", "Ctrl+Shift+L"),
            new(HelpFor.CodeEditor, "Back to one cursor", "Escape")
        ]),
        new("Folding",
        [
            new(HelpFor.CodeEditor, "Fold or unfold what the cursor is in", "Alt+,"),
            new(HelpFor.CodeEditor, "Fold everything, or unfold it", "Alt+.")
        ]),
        new("View",
        [
            new(HelpFor.BothEditors, "Larger, smaller or usual text", "Ctrl++", "Ctrl+-", "Ctrl+0"),
            new(HelpFor.CodeEditor, "Wrap long lines, or don't", "Alt+Z"),
            new(HelpFor.BothEditors, "Switch between the code editor and the simple editor", "Alt+Shift+E")
        ])
    ];
}
