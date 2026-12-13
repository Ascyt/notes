using Notes.Features.Redirects;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>A listed redirect as a row: under "Redirects", or after the pinned entries (docs/preferences/redirects.md, In the listing).</summary>
public sealed class _RedirectRow
{
    public required RedirectLink Redirect { get; init; }

    /// <summary>Whether the entries of the listing have a box to select them: it has none, but stays in line with them.</summary>
    public bool KeepsSpaceOfCheckbox { get; init; }
}
