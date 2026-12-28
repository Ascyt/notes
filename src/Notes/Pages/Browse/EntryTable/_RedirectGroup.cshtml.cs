using Notes.Features.Redirects;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>
/// The listed redirects of the directory that aren't pinned, under "Redirects", after the other parts of the listing
/// (docs/preferences/redirects.md).
/// </summary>
public sealed class _RedirectGroup
{
    /// <summary>The listing the group is part of.</summary>
    public required DirectoryView Listing { get; init; }

    public IReadOnlyList<RedirectLink> Redirects => Listing.UnpinnedRedirects;
}
