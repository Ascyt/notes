using Notes.Features.Keywords;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;

namespace Notes.Features.Markdown.References.InEditor;

/// <summary>A reference in the text of an editor, for its script (editor-references.ts), which colors it.</summary>
/// <param name="Start">Where it starts in the text, with each line break counted as one character.</param>
/// <param name="End">The first character after it.</param>
/// <param name="IsFound">Whether it leads anywhere for the reader. Otherwise it is red.</param>
/// <param name="OnLight">Its color in the light theme (<c>#rrggbb</c>), or null for the usual one: green.</param>
/// <param name="OnDark">The same for the dark ones.</param>
public sealed record ColoredReference(int Start, int End, bool IsFound, string? OnLight = null, string? OnDark = null);

/// <summary>Finds the references in the text of an editor and their colors (docs/usage/references.md, In the editors).</summary>
public sealed class EditorReferences(MarkdownPreviews previews, ReferenceResolver resolver, ItemsInText items)
{
    /// <remarks>Asked in the request of the reader, as <see cref="MarkdownPreviews.RenderAsync"/> is.</remarks>
    public async Task<IReadOnlyList<ColoredReference>> FindAsync(string text, MarkdownPage page)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        string directory = resolver.DirectoryOf(page.PhysicalPath);
        return [.. (await previews.ReferencesInAsync(text, page))
            .Select(found => Colored(found.Reference, found.Target, text, items.FieldOf(directory, found.Reference.Field, page), directory))
            .OfType<ColoredReference>()];
    }

    /// <summary>The reference with its color, or null where the rendered file has only text.</summary>
    /// <param name="around">The field of a list that it is in, or null.</param>
    private static ColoredReference? Colored(FoundReference found, ReferenceTarget? target, string text, ListField? around, string directory)
    {
        if (!found.CanBeReplaced || ItemReferences.AsDefined(found.Reference, around, found.Field?.IsWhole == true) is null)
            return null;
        ListField? field = around?.Type.Display == ValueDisplay.Reference ? around : null;
        if (target is null || (field is not null && !ItemReferences.LeadsWhereItShould(target, field, directory))
            || (target.LacksSection && ItemReferences.TypeOf(found.Reference, target, field) == ReferenceType.Inplace))
            return target is null && ReferenceInline.IsClosingTag(text[found.Start..found.End]) ? null
                : new ColoredReference(found.Start, found.End, IsFound: false);

        ReadableColors? colors = ItemReferences.EditorColorOf(target, field) is { } color ? ReadableColors.Of(color) : null;
        return new ColoredReference(found.Start, found.End, IsFound: true, colors?.OnLight.ToString(), colors?.OnDark.ToString());
    }
}
