using Notes.Features.Helpers;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Lists;

/// <summary>Finds the lists that the files of a rendered text are items of, whose fields are then shown by their titles.</summary>
public sealed class ItemsInText(ListDefinitionStore definitions, IPathService paths)
{
    /// <summary>
    /// The definitions by the virtual paths of the directories the text is from; nothing for those that are no lists. (Whoever is shown the
    /// text may open these directories, and with them their definitions.)
    /// </summary>
    public IReadOnlyDictionary<string, ListDefinition> DefinitionsFor(MarkdownSource source)
    {
        Dictionary<string, ListDefinition> found = new(StringComparer.Ordinal);
        if (!source.Text.Contains("::"))
            return found;
        foreach (string directory in source.Parts.Select(part => part.File.Directory).Distinct())
            if (paths.ToPhysicalPath(directory) is { } physicalPath && definitions.Get(physicalPath).Definition is { } definition)
                found[directory] = definition;
        return found;
    }
}
