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
        ILocator inside = Shown.Locator($"> dl > dd > details[data-inside='{of}']");
        await Expect(inside).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("Alt+1");
        await Expect(inside).ToBeVisibleAsync();
        ILocator property = inside.Locator($"> div > dl > dt[data-property='{inner}']");
        await Expect(property).ToBeHiddenAsync();

        await inside.Locator("> summary").ClickAsync();
        await Expect(property).ToBeVisibleAsync();
        await Expect(property.Locator("[data-type]")).ToHaveTextAsync(type);
    }

    [Fact]
    public async Task On_the_preferences_page_it_is_that_of_the_layer_in_the_editor()
    {
        await OpenAsync("/docs?preferences");
        await Expect(Shown).ToHaveAttributeAsync("data-documented-properties", "user");
        await Page.Keyboard.PressAsync("Alt+1");
        await Expect(Shown.Locator("> dl")).ToBeVisibleAsync();

        // It stays open
        await Page.Locator("label[for='layer-local']").ClickAsync();
        await Expect(Shown).ToHaveAttributeAsync("data-documented-properties", "local");
        await Expect(Shown.Locator("> dl")).ToBeVisibleAsync();
    }
}
