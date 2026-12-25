using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Preferences;

/// <summary>The color of the button that leads to the preferences, where they are only set in the browser (preferences-button.ts).</summary>
public sealed class PreferencesButtonUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task It_is_green_where_the_browser_has_preferences_for_the_entry()
    {
        ILocator button = Page.Locator("#preferences-button");
        Regex green = new("text-success");
        await OpenAsync("/docs");
        await Expect(button).Not.ToHaveClassAsync(green);

        await Page.EvaluateAsync("() => localPreferences.write([{ path: '/DOCS', options: { zoom: 120 } }, { path: '/docs/a.md', inherit: true, options: {} }])");
        await Expect(button).ToHaveClassAsync(green);
        await OpenAsync("/docs");
        await Expect(button).ToHaveClassAsync(green);
        await OpenAsync("/docs/a.md");
        await Expect(button).Not.ToHaveClassAsync(green);

        // Changed in another tab
        IPage other = await Context.NewPageAsync();
        _ = await other.GotoAsync("/docs");
        await other.EvaluateAsync("() => localPreferences.write([{ path: '/docs/a.md', inherit: false, options: {} }])");
        await Expect(button).ToHaveClassAsync(green);
        await other.EvaluateAsync("() => localPreferences.clear()");
        await Expect(button).Not.ToHaveClassAsync(green);
    }
}
