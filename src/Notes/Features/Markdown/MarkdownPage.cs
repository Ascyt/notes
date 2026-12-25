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
    /// <summary>Whether references that put a file in place do so. Otherwise they are links to it.</summary>
    public bool PutsFilesInPlace { get; init; } = true;

    /// <summary>Whether fields are shown as the lists of their files say.</summary>
    public bool ShowsFieldsByLists { get; init; } = true;

    /// <summary>What says how the fields are shown in place of the list of the file, or null.</summary>
    public ListDefinition? Definition { get; init; }
}
