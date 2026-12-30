using System.Security.Claims;
using Notes.Features.Lists;

namespace Notes.Features.Markdown;

/// <summary>The page a markdown text is rendered for: which file it is of, and who reads it.</summary>
/// <param name="PhysicalPath">The file the text is of (which need not be what is on disk: it may be unsaved, or of an earlier state).</param>
/// <param name="Reader">Who the page is shown to.</param>
/// <param name="SiteHost">The host the page is served from: links to it stay in the tab, links elsewhere open a new one.</param>
/// <param name="RawQuery">What an image of the entries gets as its query, to load its bytes (of the state that is shown).</param>
/// <param name="IsEarlierState">Whether the text is of an earlier state of the file, whose references only lead there.</param>
public sealed record MarkdownPage(string PhysicalPath, ClaimsPrincipal Reader, string SiteHost, string RawQuery = "raw", bool IsEarlierState = false)
{
    /// <summary>
    /// Whether references only put in place what fits into a line: a picture, or a text of a single one (<see cref="Fields.FieldValue.MostKept"/>).
    /// Those to anything else, and the values of fields of the type <c>reference</c>, are links. For the table of a list.
    /// </summary>
    public bool OnlyPutsLinesInPlace { get; init; }

    /// <summary>The fields of the file, where the text is only made of some of them; null where it is all of the file.</summary>
    public IReadOnlyList<Fields.FieldValue>? Fields { get; init; }

    /// <summary>Whether fields are shown as the lists of their files say.</summary>
    public bool ShowsFieldsByLists { get; init; } = true;

    /// <summary>What says how the fields are shown in place of the list of the file, or null.</summary>
    public ListDefinition? Definition { get; init; }
}
