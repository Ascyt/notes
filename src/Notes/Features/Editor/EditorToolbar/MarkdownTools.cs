namespace Notes.Features.Editor.EditorToolbar;

/// <summary>Markup that the editor toolbar writes into a Markdown file.</summary>
/// <param name="Name">What _EditorToolbar.ts knows it by (<c>MarkdownMark</c>, <c>MarkdownLineKind</c> and <c>MarkdownInsertion</c> in globals.d.ts).</param>
/// <param name="Icon">Font Awesome classes of its icon.</param>
/// <param name="Key">Its shortcut (see shortcuts.ts), if any.</param>
public sealed record MarkdownTool(string Name, string Icon, string Label, string? Key = null);

/// <summary>All that the editor toolbar can write, which its buttons are made from.</summary>
public sealed class MarkdownTools(EditorToolbarTexts texts)
{
    public IReadOnlyList<MarkdownTool> Marks { get; } =
    [
        new("bold", "fa-solid fa-bold", texts.Bold, "^b"),
        new("italic", "fa-solid fa-italic", texts.Italic, "^i"),
        new("underline", "fa-solid fa-underline", texts.Underline, "^+u"),
        new("strikethrough", "fa-solid fa-strikethrough", texts.Strikethrough, "^+x"),
        new("highlight", "fa-solid fa-highlighter", texts.Highlight, "!+h"),
        new("code", "fa-solid fa-code", texts.Code, "^e")
    ];

    public IReadOnlyList<MarkdownTool> Headings { get; } =
    [
        .. Enumerable.Range(1, 6).Select(level => new MarkdownTool($"heading-{level}", "fa-solid fa-heading", texts.Heading(level),
            $"^+{level}"))
    ];

    public IReadOnlyList<MarkdownTool> Lines { get; } =
    [
        new("numbered-list", "fa-solid fa-list-ol", texts.NumberedList, "^+7"),
        new("bullet-list", "fa-solid fa-list-ul", texts.BulletList, "^+8"),
        new("task-list", "fa-solid fa-list-check", texts.TaskList, "^+9"),
        new("quote", "fa-solid fa-quote-left", texts.Quote, "!q"),
        new("code-block", "fa-solid fa-terminal", texts.CodeBlock, "^+e")
    ];

    public MarkdownTool Link { get; } = new("link", "fa-solid fa-link", texts.Link, "^k");

    /// <summary>What the Insert menu has.</summary>
    public IReadOnlyList<MarkdownTool> Insertions { get; } =
    [
        new("table", "fa-solid fa-table", texts.Table),
        new("line", "fa-solid fa-minus", texts.Line),
        new("alert", "fa-solid fa-triangle-exclamation", texts.Alert),
        new("box", "fa-regular fa-square", texts.Box),
        new("math", "fa-solid fa-square-root-variable", texts.Math),
        new("diagram", "fa-solid fa-diagram-project", texts.Diagram),
        new("footnote", "fa-solid fa-asterisk", texts.Footnote),
        new("caption", "fa-regular fa-closed-captioning", texts.Caption),
        new("abbreviation", "fa-solid fa-font", texts.Abbreviation),
        new("subscript", "fa-solid fa-subscript", texts.Subscript),
        new("superscript", "fa-solid fa-superscript", texts.Superscript),
        new("field", "fa-solid fa-i-cursor", texts.Field),
        new("longer-field", "fa-solid fa-align-left", texts.LongerField),
        new("in-place", "fa-solid fa-file-import", texts.InPlace)
    ];
}
