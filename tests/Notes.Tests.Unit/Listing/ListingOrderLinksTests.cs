using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Notes.Features.Listing;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Pages.Browse;

namespace Notes.Tests.Unit.Listing;

/// <summary>Where the heads of the columns of a list lead (<see cref="ListingOrderLinks"/>).</summary>
public sealed class ListingOrderLinksTests
{
    private static ListingOrderLinks LinksOf(ListingOrder order, string query = "", params string[] forced) => LinksOf(order, ListingOrder.Default, query, forced);

    private static ListingOrderLinks LinksOf(ListingOrder order, ListingOrder usual, string query = "", params string[] forced)
    {
        ResolvedOptions options = new(OptionSettings.All.ToDictionary(setting => setting.Name, setting => new ResolvedSetting(setting.Name,
            setting.Name == OptionSettings.OrderingBy ? usual.By
                : setting.Name == OptionSettings.OrderingDirection ? (usual.Descending ? "desc" : "asc") : setting.Default?.DeepClone(), forced.Contains(setting.Name) ? OptionSource.Forced : OptionSource.Default, Automatic: false)));
        return ListingOrderLinks.Of(order, options, new QueryCollection(QueryHelpers.ParseQuery(query)));
    }

    [Fact]
    public void Ascending_first_then_the_other_way_round_and_then_as_usual()
    {
        Assert.Equal("?ordering.by=field%3Aborn&ordering.direction=asc", LinksOf(ListingOrder.Default).LinkOf("field:born")?.Href);
        Assert.Equal("?ordering.by=field%3Aborn&ordering.direction=desc", LinksOf(new ListingOrder("field:Born", false)).LinkOf("field:born")?.Href);
        // (An empty address would keep the order that the page has)
        Assert.Equal(new OrderLink("?", Clears: true), LinksOf(new ListingOrder("field:born", true)).LinkOf("field:born"));
        Assert.Equal("?theme=dark", LinksOf(new ListingOrder("field:born", true), "?theme=dark&ordering.by=field:born").LinkOf("field:born")?.Href);
    }

    [Fact]
    public void By_the_usual_column_only_the_direction_changes()
    {
        ListingOrder usual = new("title", false);
        Assert.Equal(new OrderLink("?ordering.by=title&ordering.direction=desc", Clears: false), LinksOf(usual, usual).LinkOf("title"));
        Assert.Equal(new OrderLink("?", Clears: false), LinksOf(new ListingOrder("title", true), usual).LinkOf("title"));
        Assert.Equal(new OrderLink("?", Clears: false), LinksOf(new ListingOrder("field:born", true), usual).LinkOf("title"));
    }

    [Fact]
    public void What_else_is_shown_goes_along_and_what_else_is_done_does_not()
        => Assert.Equal("?showUnlisted=&theme=dark&ordering.by=title&ordering.direction=asc",
            LinksOf(ListingOrder.Default, "?showUnlisted&new-file&theme=dark&Ordering.By=size&ordering.direction=desc").LinkOf("title")?.Href);

    [Fact]
    public void What_the_configuration_forces_is_not_offered()
    {
        Assert.Null(LinksOf(ListingOrder.Default, "", OptionSettings.OrderingBy).LinkOf("title")?.Href);
        // (By another column it is still ordered, the way that is forced)
        ListingOrderLinks oneWay = LinksOf(new ListingOrder("title", true), "", OptionSettings.OrderingDirection);
        Assert.Equal(new OrderLink("?", Clears: true), oneWay.LinkOf("title"));
        Assert.Equal("?ordering.by=field%3Aborn", oneWay.LinkOf("field:born")?.Href);
        Assert.Null(LinksOf(new ListingOrder("title", true), new ListingOrder("title", true), "", OptionSettings.OrderingDirection).LinkOf("title"));
    }
}
