using Notes.Features.Redirects;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>
/// The listed redirects of the directory that aren't pinned, under "Redirects", after the other parts of the listing
/// (docs/preferences/redirects.md).
/// </summary>
public sealed class _RedirectGroup
{
    public IReadOnlyList<RedirectLink> Redirects { get; init; } = [];

    /// <summary>Whether the entries of the listing can be selected, so have a box, which the rows stay in line with.</summary>
    public bool CanSelect { get; init; }
}
