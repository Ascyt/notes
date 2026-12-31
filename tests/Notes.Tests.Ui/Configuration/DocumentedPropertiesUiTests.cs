using Microsoft.Playwright;

namespace Notes.Tests.Ui.Configuration;

/// <summary>What can be set, below the editors of the pages that edit JSON (_DocumentedProperties.cshtml).</summary>
public sealed class DocumentedPropertiesUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    protected override TestUser User => Users.Admin;

    private ILocator Shown => Page.Locator("[data-documented-properties]:not([hidden])");

    [Theory]
    [InlineData("/docs?config", "archive", "compressionLevel", "number")]
    [InlineData("/docs/a.md?config", "options", "pinned", "boolean | null")]
    [InlineData("/docs?perms", "perms", "inherit", "boolean")]
    [InlineData("/docs?listdef", "fields", "", "string | array of string | object")]
    [InlineData("/_/Account?preferences", "profile", "color", "string | null")]
    public async Task What_is_in_an_object_opens_below_it(string url, string of, string inner, string type)
    {
        await OpenAsync(url);
        await Expect(Shown).ToHaveCountAsync(1);
        ILocator outer = Shown.Locator($"> ul > li[data-property='{of}'] > details");
        await Expect(outer).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("Alt+1");
        await Expect(outer).ToBeVisibleAsync();
        ILocator property = outer.Locator($"> ul > li[data-property='{inner}']");
        await Expect(property).ToBeHiddenAsync();

        await outer.Locator("> summary").ClickAsync();
        await Expect(property).ToBeVisibleAsync();
        await Expect(property.Locator("[data-type]").First).ToHaveTextAsync(type);
    }

    [Fact]
    public async Task It_is_fetched_when_it_is_opened_and_only_once_unless_that_fails()
    {
        int requests = 0;
        bool fails = true;
        await Page.RouteAsync("**/*fragment=json-description*", async route =>
        {
            requests++;
            await (fails ? route.FulfillAsync(new() { Status = 500 }) : route.ContinueAsync());
        });
        await OpenAsync("/docs?config");
        Assert.Equal(0, requests);
        ILocator summary = Shown.Locator("> summary");

        await summary.ClickAsync();
        await Expect(Shown.Locator("[data-not-loaded]")).ToBeVisibleAsync();
        await Expect(Shown.Locator(".spinner-border")).ToBeHiddenAsync();

        fails = false;
        await summary.ClickAsync(); // (closes it)
        await summary.ClickAsync();
        await Expect(Shown.Locator("> ul")).ToBeVisibleAsync();
        await Expect(Shown.Locator(".loading-extra")).ToHaveCountAsync(0);

        int requestsUntilThere = requests;
        await summary.ClickAsync();
        await Expect(Shown.Locator("> ul")).ToBeHiddenAsync();
        await summary.ClickAsync();
        await Expect(Shown.Locator("> ul")).ToBeVisibleAsync();
        Assert.Equal(requestsUntilThere, requests);
    }

    [Fact]
    public async Task On_the_preferences_page_it_is_that_of_the_layer_in_the_editor()
    {
        await OpenAsync("/docs?preferences");
        await Expect(Shown).ToHaveAttributeAsync("data-documented-properties", "user");
        await Page.Keyboard.PressAsync("Alt+1");
        await Expect(Shown.Locator("> ul")).ToBeVisibleAsync();

        // It stays open
        await Page.Locator("label[for='layer-local']").ClickAsync();
        await Expect(Shown).ToHaveAttributeAsync("data-documented-properties", "local");
        await Expect(Shown.Locator("> ul")).ToBeVisibleAsync();
    }
}
