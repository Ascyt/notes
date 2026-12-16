using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Markdown.Preview;

/// <summary>The rendered text of a markdown file: on its page, and on its own for a text that isn't saved (<see cref="RenderUnsavedHandler"/>).</summary>
public class _MarkdownBlocks : PageModel
{
    public required IReadOnlyList<string> Blocks { get; init; }
}
