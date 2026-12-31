using Notes.Features.Components.Assets;
using Notes.Features.Markdown.References;

namespace Notes.Features.Keywords.Editing;

/// <summary>
/// The texts of the dialog of the keywords (<see cref="_KeywordsModal"/>), of its script, and of saving them. A site with texts of its own
/// derives from this class and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>. What is wrong with a
/// keyword is in <see cref="Configuration.ConfigTexts"/>.
/// </summary>
public class KeywordsDialogTexts
{
    public virtual string Title(bool isFile) => isFile ? "Keywords of this file" : "Keywords of this directory";

    /// <summary>For who may open them, but not save them.</summary>
    [NotForScripts]
    public virtual string IsReadOnly => "You may see them, but not change them.";

    /// <summary>The heading of a part.</summary>
    /// <param name="isApplied">Whether it is what applies to a file, rather than what a directory sets.</param>
    public virtual string Heading(string part, bool isApplied) => part switch
    {
        KeywordsParser.KeywordsKey => "Keywords",
        KeywordsParser.DefaultKey => "Default values",
        KeywordsParser.IncludeFromKey => "Include keywords from",
        _ => part
    };

    /// <summary>What a part is about, below its heading.</summary>
    public virtual string About(string part, bool isFile, bool isApplied) => part switch
    {
        KeywordsParser.KeywordsKey when isFile => "Names that Markdown files can mention this file by.",
        KeywordsParser.KeywordsKey => "Names that Markdown files can mention this directory by.",
        KeywordsParser.DefaultKey when isApplied => "What applies to the keywords of this file where they don't say otherwise. The directories above set it.",
        KeywordsParser.DefaultKey => "What the keywords of the files and directories in this one have in common.",
        KeywordsParser.IncludeFromKey => "Whose keywords the files in this directory and below can use. Where nothing is set, that is as in the directory above.",
        _ => ""
    };

    /// <summary>What can be written into a part, as a hint; "" for none.</summary>
    public virtual string Example(string part) => part switch
    {
        KeywordsParser.KeywordsKey => "[{ \"name\": \"@johndoe\" }]",
        KeywordsParser.DefaultKey => "{ \"namePrefix\": \"@\", \"type\": \"link\" }",
        KeywordsParser.IncludeFromKey => "[{ \"path\": \"/people\", \"recursive\": true }]",
        _ => ""
    };

    [NotForScripts]
    public virtual string ForExample => "For example:";

    /// <summary>Of a part that can't be changed and has nothing in it.</summary>
    [NotForScripts]
    public virtual string NothingSet => "Nothing is set.";

    /// <summary>Before the keywords as they are written in a file.</summary>
    [NotForScripts]
    public virtual string WrittenAs => "In a file:";

    // The list of the keywords that can be used

    [NotForScripts]
    public virtual string UsableKeywords => "Usable keywords";

    public virtual string NoUsableKeywords(bool isFile) => isFile ? "There are no keywords that this file can use." : "There are no keywords that the files in this directory can use.";

    [NotForScripts]
    public virtual string UsableWritten => "Keyword";
    [NotForScripts]
    public virtual string UsableShownAs => "Shown as";
    [NotForScripts]
    public virtual string UsableEntry => "Of";
    [NotForScripts]
    public virtual string OnlyInBrackets => "Only counts in angle brackets";

    /// <summary>What a keyword is shown as where the file doesn't say.</summary>
    /// <param name="title">The text it has there, or null for the keyword itself.</param>
    public virtual string ShownAs(ReferenceType type, string? title)
    {
        string kind = type switch
        {
            ReferenceType.Inplace => "In place",
            ReferenceType.Link => "Link",
            _ => "Card"
        };
        return title is null ? kind : $"{kind}, \"{title}\"";
    }

    public virtual string MoreUsableKeywords(int shown) => $"Only the first {shown} are listed.";

    [NotForScripts]
    public virtual string Save => "Save";
    [NotForScripts]
    public virtual string Close => "Close";

    // What the server answers

    /// <summary>For who may only see them.</summary>
    [NotForScripts]
    public virtual string CantChange => "You may see these keywords, but not change them. Nothing was saved.";

    [NotForScripts]
    public virtual string NotTheParts => "This isn't what the keywords of this entry consist of. Nothing was saved.";
    [NotForScripts]
    public virtual string NotTogether => "With this, the file with the keywords in this directory (.keywords.json) wouldn't be valid any more. Nothing was saved.";
    [NotForScripts]
    public virtual string CommentOutside => "A comment can only be inside of the brackets.";
    [NotForScripts]
    public virtual string SavedIsInvalid => "The keywords in this directory are saved, but don't count: something in their file (.keywords.json) isn't valid.";

    [NotForScripts]
    public virtual string CantBeEdited
        => "The file with the keywords in this directory (.keywords.json) can't be read, so they don't count and can't be changed here. An admin can put it right as text, on the page of the directory's keywords.";

    /// <summary>On the page of the file as text, for who isn't shown one that isn't valid.</summary>
    [NotForScripts]
    public virtual string OnlyAdminsRepairIt => "Until it is valid again, only admins see it as text. What you may change can be put right in the dialog of the keywords.";

    /// <summary>The link to the page with the file as text.</summary>
    public virtual string AsText(bool canChange) => canChange ? "Edit as text" : "View as text";

    // The script's

    public virtual string NothingToSave => "There is nothing to save.";
    public virtual string NotValid => "This is not valid.";
    public virtual string Saved => "The keywords were saved.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save ({status}).";

    public virtual string LeaveUnsaved => "There are changes that aren't saved. Close anyway?";
    public virtual string ReadOnlyHint => "This can't be changed here.";
}
