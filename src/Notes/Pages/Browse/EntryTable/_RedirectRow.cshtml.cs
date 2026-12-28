using Notes.Features.Redirects;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>A listed redirect as a row: under "Redirects", or after the pinned entries (docs/preferences/redirects.md, In the listing).</summary>
public sealed class _RedirectRow
{
    public required RedirectLink Redirect { get; init; }

    /// <summary>The listing it is part of.</summary>
    public required DirectoryView Listing { get; init; }

    /// <summary>The group of the redirects for the selection script (<c>data-group</c>), the pinned ones too, as for entries.</summary>
    public const string SelectionGroup = "redirects";

    /// <summary>The path an entry of its name would have, with the directory as it is called, however the address writes it.</summary>
    public string Path => Listing.CanonicalVirtualPath == "" ? Redirect.ShortName : Listing.CanonicalVirtualPath + "/" + Redirect.ShortName;

    public bool IsSelected => Listing.IsRedirectSelected(Path);
}
