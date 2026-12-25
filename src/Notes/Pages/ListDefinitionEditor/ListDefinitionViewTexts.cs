namespace Notes.Pages.ListDefinitionEditor;

/// <summary>
/// The texts of the page of a list's definition (<see cref="ListDefinitionView"/>) and its script. A site with texts of its own derives from
/// this class and registers it in place of this one, as for <see cref="Features.Components.Toolbar.ToolbarTexts"/>. What is wrong with a
/// definition is in <see cref="Features.Lists.ListTexts"/>.
/// </summary>
public class ListDefinitionViewTexts
{
    public virtual string About => "Definition of this list: the fields of each Markdown file in this directory.";
    public virtual string AboutMaking => "A definition makes this directory a list: it says which fields each Markdown file in it has. The files stay as they are.";

    /// <summary>For who may open the definition, but not save it.</summary>
    public virtual string IsReadOnly => "You may see it, but not change it.";

    public virtual string ConfirmDeletion => "Delete the definition";
    public virtual string WillBeDeleted => "The definition will be deleted, which makes this an ordinary directory again. The files in it stay as they are, with their fields.";
    public virtual string Delete => "Delete the definition";
    public virtual string Cancel => "Cancel";
    public virtual string Close => "Close";

    // The script's

    public virtual string NothingToSave => "There is nothing to save.";
    public virtual string NothingToDelete => "This directory has no definition.";
    public virtual string NotValid => "This is not valid.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save ({status}).";

    public virtual string DeleteFailed => "Failed to delete ({status}).";
    public virtual string Deleted => "The definition was deleted.";
}
