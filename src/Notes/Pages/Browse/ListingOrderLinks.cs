using Microsoft.AspNetCore.Http.Extensions;
using Notes.Features.Listing;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Pages.Browse;

/// <summary>
/// The addresses that order a listing by something else, the other way round, or as usual again (docs/usage/lists.md, Order), for the heads of
/// its columns.
/// </summary>
/// <param name="order">The order it is shown in.</param>
/// <param name="usual">Its order without anything in the address.</param>
/// <param name="kept">What else the address of the page asks for that goes along.</param>
public sealed class ListingOrderLinks(ListingOrder order, ListingOrder usual, IReadOnlyList<KeyValuePair<string, string>> kept, bool canChangeBy,
    bool canChangeDirection)
{
    /// <param name="options">The options of the directory without those of the address. What the configuration forces, the address can't change.</param>
    public static ListingOrderLinks Of(ListingOrder order, ResolvedOptions options, IQueryCollection query)
    {
        // Only what is about how the page is shown: anything else the address may have asked to be done
        string[] ordering = [OptionSettings.OrderingBy, OptionSettings.OrderingDirection];
        List<KeyValuePair<string, string>> kept = [.. query
            .Where(parameter => parameter.Key == DirectoryView.ShowUnlistedParameter
                || (OptionSettings.FindIgnoringCase(parameter.Key) is { InAddress: true } setting && !ordering.Contains(setting.Name)))
            .Select(parameter => KeyValuePair.Create(parameter.Key, parameter.Value.ToString()))];
        return new ListingOrderLinks(order, ListingOrder.Of(options), kept, IsFree(OptionSettings.OrderingBy), IsFree(OptionSettings.OrderingDirection));

        bool IsFree(string setting) => options[setting].Source != OptionSource.Forced;
    }

    /// <summary>Which way the listing is ordered by it (<c>title</c>, <c>field:born</c>): true for descending, null if it isn't.</summary>
    public bool? IsDescendingBy(string by) => IsBy(order, by) ? order.Descending : null;

    /// <summary>
    /// Orders by it: ascending at first, then descending, then as usual again. Where the usual order is by it too, only its direction changes.
    /// Null where nothing can be changed.
    /// </summary>
    public OrderLink? LinkOf(string by)
    {
        bool? isDescending = IsDescendingBy(by);
        bool isUsual = IsBy(usual, by);
        if (isDescending is null)
            return canChangeBy ? LinkTo(new ListingOrder(by, canChangeDirection ? false : order.Descending)) : null;
        if (canChangeDirection && (isDescending == false || isUsual))
            return LinkTo(new ListingOrder(by, isDescending == false));
        return isUsual ? null : new OrderLink(AddressOf([]), Clears: true);
    }

    private static bool IsBy(ListingOrder order, string by) => string.Equals(order.By, by, StringComparison.OrdinalIgnoreCase);

    /// <summary>(The usual order needs nothing in the address.)</summary>
    private OrderLink LinkTo(ListingOrder next)
    {
        List<KeyValuePair<string, string>> ordering = [];
        bool isUsual = IsBy(usual, next.By) && usual.Descending == next.Descending;
        if (canChangeBy && !isUsual)
            ordering.Add(new(OptionSettings.OrderingBy, next.By));
        if (canChangeDirection && !isUsual)
            ordering.Add(new(OptionSettings.OrderingDirection, next.Descending ? "desc" : "asc"));
        return new OrderLink(AddressOf(ordering), Clears: false);
    }

    /// <summary>(An empty address would keep the query of the page.)</summary>
    private string AddressOf(IEnumerable<KeyValuePair<string, string>> ordering)
        => new QueryBuilder(kept.Concat(ordering)).ToString() is { Length: > 0 } query ? query : "?";
}

/// <summary>Where the head of a column leads.</summary>
/// <param name="Clears">Whether the listing is no longer ordered by the column there, but as usual.</param>
public sealed record OrderLink(string Href, bool Clears);
