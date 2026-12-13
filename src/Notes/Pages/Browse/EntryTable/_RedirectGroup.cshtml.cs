using Notes.Features.Redirects;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>The listed redirects of the directory, under "Redirects", after the other parts of the listing (docs/preferences/redirects.md).</summary>
public sealed class _RedirectGroup
{
    public IReadOnlyList<ListedRedirect> Redirects { get; init; } = [];

    public const string IntoTheNotesIcon = "fa-solid fa-share";
    public const string OtherSiteIcon = "fa-solid fa-arrow-up-right-from-square";
}
