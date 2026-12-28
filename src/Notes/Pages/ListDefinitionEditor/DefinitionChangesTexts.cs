using Notes.Features.Lists.Fields;

namespace Notes.Pages.ListDefinitionEditor;

/// <summary>
/// The texts of the dialog that asks whether the items of a list should follow its new definition (<see cref="_DefinitionChangesModal"/>). A
/// site with texts of its own derives from this class and registers it in place of this one, as for <see
/// cref="Features.Components.Toolbar.ToolbarTexts"/>. Names of fields are in backticks, which are shown as code.
/// </summary>
public class DefinitionChangesTexts
{
    public virtual string Title => "Change the items too?";
    public virtual string About => "The items of this list can follow the new definition. Nothing is saved yet.";

    /// <summary>Before the links to the other lists with these fields.</summary>
    public virtual string OtherLists => "These lists have the same fields. Their items are counted here, and follow too:";

    public virtual string ZippedLists => "The items of these stay as they are, as the lists are archived and zipped now. To have them follow, open them first:";

    public virtual string Renamed(string from, string to, int items) => $"`{from}` is renamed to `{to}` in {ItemsOf(items)}.";

    public virtual string Added(ListField field, int items)
        => $"`{field.Name}` is added to {ItemsOf(items)}, " + field.Defaults.Count switch
        {
            0 => "empty.",
            1 => "with its default.",
            _ => "with its defaults."
        };

    /// <param name="withValue">How many items have a value in it, which stays there if nothing else is said.</param>
    /// <param name="empty">How many have it without one.</param>
    public virtual string Removed(string name, int withValue, int empty)
        => (empty > 0 ? $"`{name}` is removed from {ItemsOf(empty)}, where it is empty." : $"`{name}` is removed.")
           + withValue switch
           {
               0 => "",
               1 => " 1 item has a value in it, and keeps it unless you delete it.",
               _ => $" {withValue} items have a value in it, and keep it unless you delete it."
           };

    public virtual string DeleteValues(int items) => items == 1 ? "Also delete this value" : $"Also delete these values ({items})";

    /// <summary>Where fields were added and others removed: one may only have another name.</summary>
    public virtual string FormerNameHint
        => "Was a field only renamed? Then cancel, and give the new one `renamedFrom` with the name it had, so that it keeps its values.";

    public virtual string LeftAlone(int items)
        => items == 1 ? "1 item stays as it is, as it doesn't follow the definition now, or can't be read."
            : $"{items} items stay as they are, as they don't follow the definition now, or can't be read.";

    public virtual string Others(int items)
        => items == 1 ? "1 item that you can't change stays as it is." : $"{items} items that you can't change stay as they are.";

    /// <summary>Those that aren't right even with everything done.</summary>
    public virtual string NotFollowing(int items)
        => $"{ItemsOf(items)} won't follow the new definition even so, such as where a value is missing or doesn't fit any more.";

    public virtual string OnlyNow => "If you save without changing them, this isn't offered again when you save this definition later.";

    public virtual string Cancel => "Cancel";
    public virtual string Close => "Close";
    public virtual string SaveOnly => "Save without changing items";
    public virtual string SaveAndChange => "Save and change items";

    protected virtual string ItemsOf(int count) => count == 1 ? "1 item" : $"{count} items";
}
