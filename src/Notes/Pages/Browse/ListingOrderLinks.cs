using Microsoft.AspNetCore.Http.Extensions;
using Notes.Features.Listing;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Pages.Browse;

/// <summary>
/// The addresses that order a listing by something else, or the other way round (docs/usage/lists.md, Order), for the heads of its columns.
/// </summary>
/// <param name="kept">What else the address of the page asks for that goes along.</param>
public sealed class ListingOrderLinks(ListingOrder order, IReadOnlyList<KeyValuePair<string, string>> kept, bool canChangeBy, bool canChangeDirection)
{
    /// <param name="options">The options of the directory: what the configuration forces, the address can't change.</param>
    public static ListingOrderLinks Of(ListingOrder order, ResolvedOptions options, IQueryCollection query)
    {
        // Only what is about how the page is shown: anything else the address may have asked to be done
        string[] ordering = [OptionSettings.OrderingBy, OptionSettings.OrderingDirection];
        List<KeyValuePair<string, string>> kept = [.. query
            .Where(parameter => parameter.Key == DirectoryView.ShowUnlistedParameter
                || (OptionSettings.FindIgnoringCase(parameter.Key) is { InAddress: true } setting && !ordering.Contains(setting.Name)))
            .Select(parameter => KeyValuePair.Create(parameter.Key, parameter.Value.ToString()))];
        return new ListingOrderLinks(order, kept, IsFree(OptionSettings.OrderingBy), IsFree(OptionSettings.OrderingDirection));

        bool IsFree(string setting) => options[setting].Source != OptionSource.Forced;
    }

    /// <summary>Which way the listing is ordered by it (<c>title</c>, <c>field:born</c>): true for descending, null if it isn't.</summary>
    public bool? IsDescendingBy(string by) => string.Equals(order.By, by, StringComparison.OrdinalIgnoreCase) ? order.Descending : null;

    /// <summary>Orders by it, ascending at first and then the other way round; null where that can't be changed.</summary>
    public string? HrefOf(string by)
    {
        bool? isDescending = IsDescendingBy(by);
        if (isDescending is null ? !canChangeBy : !canChangeDirection)
            return null;
        QueryBuilder query = new(kept);
        if (canChangeBy)
            query.Add(OptionSettings.OrderingBy, by);
        if (canChangeDirection)
            query.Add(OptionSettings.OrderingDirection, isDescending == false ? "desc" : "asc");
        return query.ToString();
    }
}
