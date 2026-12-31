namespace Notes.Features.Markdown.Preview;

/// <summary>
/// The texts of rendered Markdown on the page of a file, and of its scripts. A site with texts of its own derives from this class and
/// registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>. The scripts' texts are properties, with what
/// changes in braces.
/// </summary>
public class MarkdownTexts
{
    public virtual string EditHere => "Edit here";
    public virtual string ViewSourceHere => "View the source here";

    /// <summary>Above the text, in a peek opened from the editor.</summary>
    public virtual string WithUnsavedChanges => "With the changes that aren't saved yet.";

    // Above the source of a file that isn't rendered

    public virtual string TooLargeToRender(string most) => $"Shown as source: files larger than {most} are not rendered.";
    public virtual string TooSlowToRender => "Shown as source: rendering this file takes too long.";
    public virtual string CantBeRendered => "Shown as source: this file can't be rendered (its contents may be nested too deeply).";

    // In place of the file as Markdown for elsewhere, where there is none

    public virtual string TooLargeToTranslate(string most) => $"Files larger than {most} can't be shown as Markdown for other apps.";
    public virtual string TranslationTooLarge(string most) => $"As Markdown for other apps, this file would be larger than {most}, which is the most that can be shown.";
    public virtual string TooSlowToTranslate => "This file can't be shown as Markdown for other apps: it takes too long.";
    public virtual string CantBeTranslated => "This file can't be shown as Markdown for other apps (its contents may be nested too deeply).";

    /// <summary>What the editor says when typing into it.</summary>
    public virtual string TranslationCantBeChanged => "This is the file as Markdown for other apps, which can only be copied.";

    /// <summary>In the card of a directory, which doesn't tell one that is empty from one with nothing in it that the user may open.</summary>
    public virtual string NothingInDirectory => "There is nothing in it to show.";

    // The scripts'

    /// <summary>Of the link after a heading.</summary>
    public virtual string LinkToSection => "Put a link to this section into the address bar";

    /// <summary>In the card of something that isn't there or can't be opened any more.</summary>
    public virtual string CardNotShown => "This can't be shown right now.";

    public virtual string DiagramNotDrawn => "This diagram could not be drawn: {error}";

    public virtual string UnsavedNotShown => "The unsaved changes could not be shown: this is the file as it was saved last.";

    public virtual string PrintHint
        => "For the best result, uncheck \"Print headers and footers\" in the print dialog. Use a Chromium-based browser for properly styled headers and footers.";
}
