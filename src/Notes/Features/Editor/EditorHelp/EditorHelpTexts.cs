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

/// <summary>Something that can be written into a Markdown file.</summary>
/// <param name="Written">An example of it, as it is written; several are ways to do the same.</param>
public sealed record WrittenSyntax(string Does, params string[] Written);

/// <summary>What can be written for one purpose, as a part of the help that opens and closes.</summary>
public sealed record SyntaxSection(string Title, IReadOnlyList<WrittenSyntax> Entries);

/// <summary>
/// The help of the editor: what it can do, sorted by what it is for. A site with texts of its own derives from this class and registers it in
/// place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class EditorHelpTexts
{
    public virtual string CodeEditorTitle => "The code editor";
    public virtual string SimpleEditorTitle => "The simple editor";
    public virtual string Close => "Close";
    public virtual string ShortcutsTitle => "Keyboard shortcuts";

    /// <summary>What only this app knows, or not every one does (docs/usage/references.md, docs/usage/writing-markdown.md). Ordinary Markdown is left to the buttons.</summary>
    public virtual IReadOnlyList<SyntaxSection> Syntax =>
    [
        new("Keywords and paths",
        [
            new("Mention an entry by its keyword (suggested after @)", "@johndoe"),
            new("Mention an entry by its path: from the root, from here, or from the directory above", "/people/john.md", "./john.md", "../john.md"),
            new("Between other characters, with no space around it", "<@johndoe>", "<./john.md>"),
            new("With another text", "[some text](@johndoe)", "[some text](./john.md:default)"),
            new("Choose how it is shown: a card, a blue link, or what is in the entry", "@johndoe:default", "@johndoe:link", "@johndoe:inplace"),
            new("The value of a field, or a link to a section", "@johndoe#phone", "./john.md#phone"),
            new("The same of this file", "#phone"),
            new("Its title, or its name if it has none", "@johndoe$title"),
            new("Its name, without and with the extension", "@johndoe$name", "@johndoe$fileName"),
            new("Its path, or that of the directory it is in", "@johndoe$path", "@johndoe$directory"),
            new("The day it was last changed, or made", "@johndoe$modified", "@johndoe$created"),
            new("The size of the file", "@johndoe$size"),
            new("Any of these of this file", "$title", "$modified"),
            new("Several together", "<@johndoe#phone:inplace>", "<$title:link>"),
            new("Only text, no reference", "\\@johndoe", "\\#phone")
        ]),
        new("Other syntax",
        [
            new("An item of a numbered list that counts by itself", ". Item"),
            new("A field: a value with a name", "phone:: +43 660 1234567"),
            new("A longer field, with anything in it", "about::\nSeveral lines\n::"),
            new("A box", ":::note\nText\n:::"),
            new("An alert, also TIP, IMPORTANT, WARNING or CAUTION", "> [!NOTE]\n> Text"),
            new("A task, open or done", "- [ ] Task", "- [x] Task"),
            new("Highlighted, underlined or struck through", "==text==", "++text++", "~~text~~"),
            new("Subscript and superscript", "H~2~O", "x^2^"),
            new("Math, in the text or on lines of its own", "$x^2$", "$$\nx^2\n$$"),
            new("A diagram (Mermaid)", "```mermaid\ngraph LR\n  A --> B\n```"),
            new("A footnote, and its text anywhere in the file", "text[^1]", "[^1]: The footnote"),
            new("An abbreviation, explained wherever it is in the file", "*[HTML]: HyperText Markup Language"),
            new("A caption below an image or anything else", "^^^\n![](./photo.jpg)\n^^^ The caption"),
            new("An emoji", ":joy:")
        ])
    ];

    /// <summary>The shortcuts, sorted by what they are for.</summary>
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
