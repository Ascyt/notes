using Notes.Features.Keywords;
using Notes.Features.Markdown.References;

namespace Notes.Features.Lists.Fields;

/// <summary>What a list says about the references in its items (docs/administration/lists.md, How a reference is shown).</summary>
internal static class ItemReferences
{
    /// <summary>
    /// The reference with the type that its field gives it, where it has none itself. Null where the value isn't a reference to anything, as the
    /// field shows it as it is written.
    /// </summary>
    /// <param name="field">The field it is in, or null outside of the fields of a list.</param>
    /// <param name="around">Where in the file it is; null outside of a field.</param>
    public static EntryReference? AsDefined(EntryReference reference, ListField? field, FieldAround? around) => around is null ? reference : field?.DisplayOf(around.Value) switch
    {
        null or ValueDisplay.Markdown => reference,
        ValueDisplay.Reference when around.IsWhole => reference with { Type = reference.Type ?? field!.ReferenceStyle.Type },
        _ => null
    };

    /// <summary>The field, if what is in it is a value of the type <c>reference</c>.</summary>
    public static ListField? IfReference(ListField? field, FieldAround? around)
        => around is not null && field?.DisplayOf(around.Value) == ValueDisplay.Reference ? field : null;

    /// <summary>What the reference is shown as: what is written closest to it counts.</summary>
    /// <param name="field">The field of the type <c>reference</c> that it is the value of, or null.</param>
    public static ReferenceType TypeOf(EntryReference reference, ReferenceTarget? target, ListField? field)
        => reference.Type ?? field?.ReferenceStyle.Type ?? target?.Keyword?.Type ?? (field is null ? ReferenceType.Default : ReferenceType.Link);

    /// <summary>The text it is shown as in the field, or null for what is written.</summary>
    public static string? TitleOf(ReferenceTarget target, ListField field)
        => (field.ReferenceStyle.Title is { } title ? title.Value : target.Keyword?.Title) ?? target.EntryTitle;

    /// <summary>The color of its link or card, or null for the usual one.</summary>
    /// <param name="field">The field of the type <c>reference</c> that it is the value of, or null.</param>
    public static KeywordColor? PreviewColorOf(ReferenceTarget target, ListField? field)
        => field?.ReferenceStyle.PreviewColor is { } color ? color.Value : target.Keyword?.PreviewColor;

    /// <summary>The same for the color of the text that is put in its place.</summary>
    public static KeywordColor? InplaceColorOf(ReferenceTarget target, ListField? field)
        => field?.ReferenceStyle.InplaceColor is { } color ? color.Value : target.Keyword?.InplaceColor;

    /// <summary>The same for the color of what is written, in the editors.</summary>
    public static KeywordColor? EditorColorOf(ReferenceTarget target, ListField? field)
        => field?.ReferenceStyle.EditorColor ?? target.Keyword?.EditorColor;

    /// <summary>Whether the reference leads into one of the directories the field is about.</summary>
    /// <param name="directory">The virtual path of the list.</param>
    public static bool LeadsWhereItShould(ReferenceTarget target, ListField field, string directory)
    {
        if (field.To.Count == 0)
            return true;
        if (string.IsNullOrEmpty(target.EntryPath)) // (another site, or the root, which is in nothing)
            return false;
        string parent = target.EntryPath[..Math.Max(0, target.EntryPath.LastIndexOf('/'))];
        return field.To.Any(to => string.Equals(KeywordSources.PathOf(to, directory), parent, StringComparison.OrdinalIgnoreCase));
    }
}
