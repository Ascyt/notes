using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Media;

namespace Notes.Features.Markdown.Cards;

/// <summary>What is in the card of a reference (<see cref="ReferenceCardHandler"/>): a rendered text, or an image or video.</summary>
public class _ReferenceCard : PageModel
{
    public IReadOnlyList<string> Blocks { get; init; } = [];

    /// <summary>What the file is, unless it is a text.</summary>
    public MediaKind Media { get; init; }

    /// <summary>The name of the image or video.</summary>
    public string Name { get; init; } = "";
}
