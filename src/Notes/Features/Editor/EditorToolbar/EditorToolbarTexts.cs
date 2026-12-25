namespace Notes.Features.Editor.EditorToolbar;

/// <summary>
/// The texts of the editor toolbar. A site with texts of its own derives from this class and registers it in place of this one, as for
/// <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class EditorToolbarTexts
{
    /// <summary>The toolbar, read out.</summary>
    public virtual string Toolbar => "Editor toolbar";

    public virtual string Bold => "Bold";
    public virtual string Italic => "Italic";
    public virtual string Underline => "Underline";
    public virtual string Strikethrough => "Strikethrough";
    public virtual string Highlight => "Highlight";
    public virtual string Code => "Code";
    public virtual string Subscript => "Subscript";
    public virtual string Superscript => "Superscript";

    public virtual string Headings => "Heading";
    public virtual string Heading(int level) => $"Heading {level}";
    public virtual string NumberedList => "Numbered list";
    public virtual string BulletList => "Bullet list";
    public virtual string TaskList => "Task list";
    public virtual string Quote => "Quote";
    public virtual string CodeBlock => "Code block";
    public virtual string Link => "Link";

    public virtual string Insert => "Insert";
    public virtual string Table => "Table";
    public virtual string Line => "Line";
    public virtual string Alert => "Alert";
    public virtual string Box => "Box";
    public virtual string Math => "Math";
    public virtual string Diagram => "Diagram";
    public virtual string Footnote => "Footnote";
    public virtual string Caption => "Image with a caption";
    public virtual string Abbreviation => "Abbreviation";
    public virtual string Field => "Field";
    public virtual string LongerField => "Longer field";
    public virtual string InPlace => "Another file, in place";

    public virtual string Help => "Help for this editor";

    // Why the buttons can't be used where the cursor is

    public virtual string NotInCode => "In code, this would only be text.";
    public virtual string NotInMath => "In math, this would only be text.";
}
