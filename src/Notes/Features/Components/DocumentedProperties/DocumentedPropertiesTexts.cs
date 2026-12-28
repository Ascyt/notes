namespace Notes.Features.Components.DocumentedProperties;

/// <summary>
/// The texts around the documented properties (<see cref="_DocumentedProperties"/>). What is said of each is in its schema. A site with texts
/// of its own derives from this class and registers it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class DocumentedPropertiesTexts
{
    public virtual string Title => "What can be set";

    /// <summary>Before the type of all of it.</summary>
    public virtual string Whole => "All of it is:";

    public virtual string IsRequired => "(required)";

    /// <summary>In place of the name of what is one of many.</summary>
    public virtual string NameOf(DocumentedPlace place) => place == DocumentedPlace.EachItem ? "each item" : "any name";

    /// <summary>Before a few values, on the same line.</summary>
    public virtual string OneOf => "One of:";

    /// <summary>Opens the values, each with what it means.</summary>
    public virtual string Values(int count) => $"The {count} values";

    /// <summary>Opens what can be set in a property.</summary>
    public virtual string Inside(DocumentedProperty property) => property.Name == "" ? "What can be set in it" : $"What can be set in {property.Name}";
}
