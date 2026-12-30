namespace Notes.Features.Components.DocumentedProperties;

/// <summary>
/// The texts around the documented properties (<see cref="_DocumentedProperties"/>). What is said of each is in its schema. A site with texts
/// of its own derives from this class and registers it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class DocumentedPropertiesTexts
{
    /// <summary>Before the type of all of it.</summary>
    public virtual string Title => "JSON description";

    public virtual string IsRequired => "(required)";

    /// <summary>In place of the name of what is one of many.</summary>
    public virtual string NameOf(DocumentedPlace place) => place == DocumentedPlace.EachItem ? "each item" : "any name";

    /// <summary>Before a few values, on the same line.</summary>
    public virtual string OneOf => "One of:";
}
