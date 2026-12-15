using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Helpers;
using Notes.Features.HistoryViewing.Changes;
using Notes.Features.Markdown;
using Notes.Features.Markdown.Titles;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>Which of the tables of a listing a group is.</summary>
public enum EntryGroupKind
{
    /// <summary>
    /// The pinned entries of every kind (directories, then files, then media) and the pinned redirects, as rows; only there if there are any.
    /// </summary>
    Pinned,

    Directories,

    /// <summary>The files without the media, which have a grid of their own (<see cref="MediaGrid._MediaGroup"/>).</summary>
    Files
}

/// <summary>A row of a table: the entry, its kind, and its place among the entries of its kind (the pinned of the kind counted first).</summary>
public sealed record EntryRow(ListedEntry Entry, EntryType Type, int Index);

/// <summary>
/// One of the tables of a listing: its pinned entries, its directories or its files, each a row with its number, icon and name, and below the
/// directories and the files the button that adds one. An empty group is only its button, which then says what it adds.
/// </summary>
public class _EntryGroup : PageModel
{
    /// <summary>The styles of the tables, by their path in the library (see <see cref="Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Pages/Browse/EntryTable/_EntryGroup.css";

    /// <summary>Opens a markdown file in the other of its views on Alt and a click, by its path in the library.</summary>
    public const string Script = "Pages/Browse/EntryTable/_EntryGroup.js";

    public EntryGroupKind Kind { get; init; }

    /// <summary>The listing the group is part of: its entries, and what may be done with them.</summary>
    public DirectoryView Listing { get; init; } = null!;

    /// <summary>
    /// Whether it is the last part of the listing, with no margin below it: the page's own padding is all there is before the footer.
    /// </summary>
    public bool IsLast { get; init; }

    public bool IsPinned => Kind == EntryGroupKind.Pinned;

    /// <summary>The rows, in order. The pinned are numbered first in their kind, so the others of the kind go on from there.</summary>
    public IReadOnlyList<EntryRow> Rows => Kind switch
    {
        EntryGroupKind.Pinned => [.. RowsOf(EntryType.Directory, pinned: true), .. RowsOf(EntryType.File, pinned: true),
            .. RowsOf(EntryType.Media, pinned: true)],
        EntryGroupKind.Directories => [.. RowsOf(EntryType.Directory, pinned: false)],
        _ => [.. RowsOf(EntryType.File, pinned: false)]
    };

    private IEnumerable<EntryRow> RowsOf(EntryType type, bool pinned)
    {
        int offset = pinned ? 0 : Listing.PinnedOf(type).Length;
        return (pinned ? Listing.PinnedOf(type) : Listing.UnpinnedOf(type)).Select((entry, i) => new EntryRow(entry, type, offset + i));
    }

    /// <summary>The pinned redirects, below the pinned entries; none in the other groups.</summary>
    public IReadOnlyList<Features.Redirects.RedirectLink> Redirects => IsPinned ? Listing.PinnedRedirects : [];

    /// <summary>The name of the group, in its id.</summary>
    public string Group => Kind switch
    {
        EntryGroupKind.Pinned => "pinned",
        EntryGroupKind.Directories => "directories",
        _ => "files"
    };

    /// <summary>
    /// The group of a row's kind for the selection script (<c>data-group</c>): a pinned row is selected with the others of its kind (by the box
    /// above them too).
    /// </summary>
    public static string SelectionGroupOf(EntryRow row) => row.Type switch
    {
        EntryType.Directory => "directories",
        EntryType.File => "files",
        _ => "media"
    };

    public string IconOf(EntryRow row) => row.Type == EntryType.Directory ? EntryIcons.Directory : EntryIcons.OfFile(Listing.NameOf(row.Entry.Path));

    // The shortcuts: the number opens, with Ctrl it selects, "a" selects all; with Shift for the files, Alt for the media (which select with
    // Alt+Shift, as Ctrl+Alt is AltGr on many keyboards)
    private static string OpenModifiers(EntryType type) => type switch
    {
        EntryType.Directory => "",
        EntryType.File => "+",
        _ => "!"
    };

    private static string SelectModifiers(EntryType type) => type == EntryType.Media ? "!+" : "^" + OpenModifiers(type);

    public string SelectAllKey => OpenModifiers(Kind == EntryGroupKind.Directories ? EntryType.Directory : EntryType.File) + "a";

    public static string? OpenKey(EntryRow row) => DirectoryView.NumberKey(row.Index, OpenModifiers(row.Type));

    public static string? SelectKey(EntryRow row) => DirectoryView.NumberKey(row.Index, SelectModifiers(row.Type));

    public string Number(EntryRow row) => DirectoryView.NumberText(row.Index, Listing.CountOf(row.Type));

    /// <summary>Whether the entry opens rendered and has an editor besides (<c>?edit</c>), one of which Alt and a click on it opens.</summary>
    public static bool HasEditor(EntryRow row) => row.Type == EntryType.File && MarkdownTitles.IsMarkdown(row.Entry.Path);

    /// <summary>The address the link of a row leads to: a Markdown file's editor where <c>openMarkdownIn</c> says so.</summary>
    public static string HrefOf(EntryRow row, string virtualPath)
        => VirtualPaths.ToAddress(virtualPath) + (row.Entry.OpensInEditor ? "?edit" : "");

    /// <summary>The look of the link of an entry: what a commit deleted has its name struck through, as it is gone after it.</summary>
    public static string LinkDecoration(ListedEntry entry)
        => entry.Mark == ChangeMark.Deleted ? "text-decoration-line-through" : "text-decoration-none";

    /// <summary>The row of an entry that can't be opened (see <see cref="ListedEntry.CanOpen"/>).</summary>
    public _UnopenableEntry UnopenableRow(EntryRow row)
    {
        ListedEntry entry = row.Entry;
        // One without history leads to the entry as it is now, whose page says why; one that is gone now leads nowhere, nor does a locked one.
        // One that a password locks leads to where it is asked for.
        string? href = (entry.Kind == ListedKind.NoHistory && entry.ExistsNow) || entry.Kind == ListedKind.PasswordLocked
            ? VirtualPaths.ToAddress(Listing.ToVirtualPath(entry.Path))
            : null;
        return new _UnopenableEntry
        {
            Name = Listing.NameOf(entry.Path),
            IsDirectory = row.Type == EntryType.Directory,
            Icon = IconOf(row),
            Kind = entry.Kind,
            Archived = entry.Archived,
            Problem = entry.Problem,
            ArchiveEncrypted = entry.ArchiveEncrypted,
            ZipProgress = entry.ZipProgress,
            Address = VirtualPaths.ToAddress(Listing.ToVirtualPath(entry.Path)),
            Number = Number(row),
            Href = href,
            Key = href is null ? null : OpenKey(row),
            ShowsCheckbox = Listing.CanSelect,
            VirtualPath = Listing.ToVirtualPath(entry.Path),
            Group = SelectionGroupOf(row),
            IsSelected = Listing.IsSelected(Listing.ToVirtualPath(entry.Path)),
            SelectKey = SelectKey(row)
        };
    }
}
