using System.Security.Claims;
using Notes.Features.Lists;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Titles;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Listing;

/// <summary>What a listing shows of an entry beyond its name: the name it is shown by, whether it is pinned, and whether it is a list.</summary>
/// <param name="Title">Its title, or its Markdown title; null where it is shown by its name.</param>
/// <param name="IsList">Never told of a directory the user may not open.</param>
public sealed record ListedLook(string? Title, bool Pinned, bool IsList = false);

/// <summary>
/// How the entries of a directory are shown and ordered for a user (docs/preferences/listing.md), for everything that goes by the listing: the
/// listing itself, the runner, the arrows between media.
/// </summary>
public sealed class ListingArranger(EntryOptions options, MarkdownFileIndex files, ListDefinitionStore lists)
{
    /// <summary>
    /// The title and pin of the entry (physical path). One the user may not read is shown by its name, whatever its title: like a
    /// Markdown title, a title is more than the name and kind.
    /// </summary>
    /// <param name="text">The text a Markdown file has now, or null for its title as it was saved.</param>
    public ListedLook LookOf(ClaimsPrincipal user, string physicalPath, bool isDirectory, bool canRead, string? text = null)
    {
        EntryOnlyOptions own = options.EntryOnlyFor(user, physicalPath, isDirectory);
        string? title = !canRead ? null : own.Title ?? (isDirectory ? null : text is null ? files.TitleOf(physicalPath) : MarkdownTitles.Of(text));
        return new ListedLook(title, own.Pinned, canRead && isDirectory && lists.Get(physicalPath).Definition is not null);
    }

    /// <summary>
    /// Whether a link to the file (physical path) leads to its editor (<c>?edit</c>) rather than its rendered view: a Markdown file whose
    /// <c>openMarkdownIn</c> is <c>editor</c>. Alt and a click on it opens the other one.
    /// </summary>
    public bool OpensInEditor(ClaimsPrincipal user, string physicalPath)
        => MarkdownTitles.IsMarkdown(physicalPath)
           && options.SettingFor(user, physicalPath, isDirectory: false, OptionSettings.OpenMarkdownIn).Value?.GetValue<string>() == "editor";

    /// <summary>The order of the directory's listing (physical path) for the user, with the options of the page's address.</summary>
    public ListingOrder OrderOf(ClaimsPrincipal user, string physicalDirectory)
        => ListingOrder.Of(options.For(user, physicalDirectory, isDirectory: true));

    /// <summary>
    /// The entry (physical path) with the value it has of the field that the listing is ordered by, if it is by one, and the entry an item that
    /// the user may read.
    /// </summary>
    public OrderedEntry WithValue(OrderedEntry entry, string physicalPath, ListingOrder order)
    {
        if (order.Field is not { } name || !entry.CanRead || entry.IsDirectory || lists.ForItem(physicalPath)?.Find(name) is not { } field)
            return entry;
        FieldValue? value = files.FieldsOf(physicalPath)
            ?.FirstOrDefault(value => !value.IsEmpty && string.Equals(value.Name, field.Name, StringComparison.OrdinalIgnoreCase));
        return value is null ? entry : entry with { Value = new OrderedValue(field.OrderOf(value)) };
    }

    /// <summary>One kind of entries (directories, lists, files or media) in the order of the listing: the pinned first, each part in the order.</summary>
    public static IEnumerable<T> PinnedFirst<T>(IEnumerable<T> entries, Func<T, bool> isPinned, Func<T, OrderedEntry> keyOf, ListingOrder order)
    {
        List<T> all = [.. entries];
        return order.Apply(all.Where(isPinned), keyOf).Concat(order.Apply(all.Where(entry => !isPinned(entry)), keyOf));
    }
}
