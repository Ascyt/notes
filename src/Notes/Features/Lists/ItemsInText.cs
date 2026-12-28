using Notes.Features.Helpers;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Lists;

/// <summary>Finds the lists that the files of a rendered text are items of, whose fields are then shown by their titles.</summary>
public sealed class ItemsInText(ListDefinitionStore definitions, IPathService paths)
{
    /// <summary>
    /// The definitions by the virtual paths of the directories the text is from; nothing for those that are no lists. (Whoever is shown the
    /// text may open these directories, and with them their definitions.)
    /// </summary>
    public IReadOnlyDictionary<string, ListDefinition> DefinitionsFor(MarkdownSource source, MarkdownPage page)
    {
        Dictionary<string, ListDefinition> found = new(StringComparer.Ordinal);
        if (!AreShown(page) || !source.Text.Contains("::"))
            return found;
        if (page.Definition is { } given)
            return new Dictionary<string, ListDefinition> { [source.Parts[0].File.Directory] = given };
        foreach (string directory in source.Parts.Select(part => part.File.Directory).Distinct())
            if (DefinitionOf(directory) is { } definition)
                found[directory] = definition;
        return found;
    }

    /// <summary>What the list says about the field that something in a file of the directory is in; null outside of one, or of a list.</summary>
    public ListField? FieldOf(string directory, FieldAround? field, MarkdownPage page)
        => field is not null && AreShown(page) ? (page.Definition ?? DefinitionOf(directory))?.Find(field.Value.Name) : null;

    /// <summary>(An earlier state of a list is shown as an ordinary directory.)</summary>
    private static bool AreShown(MarkdownPage page) => page is { ShowsFieldsByLists: true, IsEarlierState: false };

    private ListDefinition? DefinitionOf(string directory)
        => paths.ToPhysicalPath(directory) is { } physicalPath ? definitions.Get(physicalPath).Definition : null;
}
