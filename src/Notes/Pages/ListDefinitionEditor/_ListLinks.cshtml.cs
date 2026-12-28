using Notes.Features.Lists;

namespace Notes.Pages.ListDefinitionEditor;

/// <summary>Lists that the user may open, as links to their definitions.</summary>
public sealed record _ListLinks(IReadOnlyList<string> VirtualPaths)
{
    /// <summary>How many are named at most.</summary>
    private const int Most = 10;

    public IEnumerable<string> Shown => VirtualPaths.Take(Most);

    public int More => Math.Max(0, VirtualPaths.Count - Most);

    public static string QueryOfDefinition => "?" + ListDefinitionHandler.DefinitionParameter;
}
