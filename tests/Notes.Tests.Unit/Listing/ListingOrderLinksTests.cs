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
    private static ListingOrderLinks LinksOf(ListingOrder order, string query = "", params string[] forced)
    {
        ResolvedOptions options = new(OptionSettings.All.ToDictionary(setting => setting.Name, setting => new ResolvedSetting(setting.Name,
            setting.Default?.DeepClone(), forced.Contains(setting.Name) ? OptionSource.Forced : OptionSource.Default, Automatic: false)));
        return ListingOrderLinks.Of(order, options, new QueryCollection(QueryHelpers.ParseQuery(query)));
    }

    [Fact]
    public void Ascending_first_and_then_the_other_way_round()
    {
        Assert.Equal("?ordering.by=field%3Aborn&ordering.direction=asc", LinksOf(ListingOrder.Default).HrefOf("field:born"));
        Assert.Equal("?ordering.by=field%3Aborn&ordering.direction=desc", LinksOf(new ListingOrder("field:Born", false)).HrefOf("field:born"));
        Assert.Equal("?ordering.by=field%3Aborn&ordering.direction=asc", LinksOf(new ListingOrder("field:born", true)).HrefOf("field:born"));
    }

    [Fact]
    public void What_else_is_shown_goes_along_and_what_else_is_done_does_not()
        => Assert.Equal("?showUnlisted=&theme=dark&ordering.by=title&ordering.direction=asc",
            LinksOf(ListingOrder.Default, "?showUnlisted&new-file&theme=dark&Ordering.By=size&ordering.direction=desc").HrefOf("title"));

    [Fact]
    public void What_the_configuration_forces_is_not_offered()
    {
        Assert.Null(LinksOf(ListingOrder.Default, "", OptionSettings.OrderingBy).HrefOf("title"));
        // (By another column it is still ordered, the way that is forced)
        ListingOrderLinks oneWay = LinksOf(new ListingOrder("title", true), "", OptionSettings.OrderingDirection);
        Assert.Null(oneWay.HrefOf("title"));
        Assert.Equal("?ordering.by=field%3Aborn", oneWay.HrefOf("field:born"));
    }
}
