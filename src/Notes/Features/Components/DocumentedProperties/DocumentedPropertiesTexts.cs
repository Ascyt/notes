namespace Notes.Features.Components.DocumentedProperties;

/// <summary>
/// The texts around the documented properties (<see cref="_DocumentedProperties"/>). What is said of each is in its schema. A site with texts
/// of its own derives from this class and registers it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class DocumentedPropertiesTexts
{
    public virtual string Title => "What can be set";
    public virtual string IsRequired => "(required)";
}
