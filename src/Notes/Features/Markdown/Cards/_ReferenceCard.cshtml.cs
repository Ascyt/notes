using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Media;

namespace Notes.Features.Markdown.Cards;

/// <summary>What is in the card of an entry (<see cref="ReferenceCardHandler"/>): a rendered text, an image or video, or the entries of a directory.</summary>
public class _ReferenceCard : PageModel
{
    public IReadOnlyList<string> Blocks { get; init; } = [];

    /// <summary>The first entries of a directory, or null for a file.</summary>
    public IReadOnlyList<CardEntry>? Entries { get; init; }

    /// <summary>What the file is, unless it is a text.</summary>
    public MediaKind Media { get; init; }

    /// <summary>The name of the image or video.</summary>
    public string Name { get; init; } = "";
}

/// <param name="Icon">The icon of the listing (Font Awesome classes).</param>
public sealed record CardEntry(string ShownName, string Icon);
