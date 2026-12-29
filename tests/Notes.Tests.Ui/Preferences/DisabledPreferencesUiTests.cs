using Microsoft.Playwright;

namespace Notes.Tests.Ui.Preferences;

/// <summary>
/// The account page and disabling preferences (docs/preferences/editing.md): the switch, the way to the editor of all preferences and back, and
/// what the pages do with the preferences of the browser while they are disabled.
/// </summary>
public sealed class DisabledPreferencesUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Switch => Page.Locator("#enable-preferences");
    private ILocator Warning => Page.Locator("#preferences-disabled-link");

    private async Task DisableAsync()
    {
        await OpenAsync("/_/Account");
        await Switch.UncheckAsync();
        await Expect(Warning).ToBeVisibleAsync();
    }

    private Task<double> ZoomAsync() => Page.EvaluateAsync<double>("() => editorZoom.factor");

    private Task<string> KeptAsync() => Page.EvaluateAsync<string>("() => JSON.stringify(localPreferences.blockOf('/'))");

    [Fact]
    public async Task The_switch_works_at_once_by_the_keyboard_and_the_navbar_leads_back_to_it()
    {
        await OpenAsync("/_/Account");
        await Expect(Switch).ToBeCheckedAsync();
        await Expect(Warning).ToHaveCountAsync(0);

        await Page.Keyboard.PressAsync("Shift+P");
        await Expect(Warning).ToBeVisibleAsync();
        await Expect(ToastOf("success")).ToBeVisibleAsync();
        await Expect(Switch).Not.ToBeCheckedAsync();

        // Another browser of the user is told, too, and on a phone
        await using IBrowserContext phone = await NewContextAsync(User);
        IPage page = await phone.NewPageAsync();
        await page.SetViewportSizeAsync(360, 700);
        _ = await page.GotoAsync("/docs/a.md");
        await Expect(page.Locator("#preferences-disabled-link")).ToBeVisibleAsync();
        await Expect(page.Locator("#preferences-disabled-link span")).ToBeHiddenAsync();
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"));

        await OpenAsync("/docs");
        await Warning.ClickAsync();
        await Switch.CheckAsync();
        await Expect(Warning).ToHaveCountAsync(0);
        await Expect(Switch).ToBeCheckedAsync();
    }

    [Fact]
    public async Task A_switch_that_fails_goes_back_and_says_so()
    {
        await OpenAsync("/_/Account");
        await Page.RouteAsync("**/_/Account?enablePreferences=*", route => route.AbortAsync());

        await Switch.ClickAsync();

        await Expect(ToastOf("danger")).ToBeVisibleAsync();
        await Expect(Switch).ToBeCheckedAsync();
        await Expect(Switch).ToBeEnabledAsync();
    }

    [Fact]
    public async Task All_preferences_are_edited_on_a_page_of_their_own()
    {
        await OpenAsync("/_/Account");
        await Page.Keyboard.PressAsync("p");
        await WaitForEditorAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/_/Account\?preferences$"));

        _ = await Page.EvaluateAsync("""() => window.editor.setValue('{ "version": "3.4.0", "entries": [ { "path": "/", "options": { "zoom": 150 } } ] }')""");
        await Page.Keyboard.PressAsync("Control+s");
        await Expect(Page.Locator("#save-button")).ToHaveAttributeAsync("aria-disabled", "true");

        // (Out of the editor, where the key deletes)
        await Page.Keyboard.PressAsync("Escape");
        await Page.Keyboard.PressAsync("Backspace");
        await Expect(Switch).ToBeCheckedAsync();
        await OpenAsync("/docs/a.md?edit");
        Assert.Equal(1.5, await ZoomAsync(), 3);
    }

    [Fact]
    public async Task What_is_chosen_on_a_page_holds_for_that_page_only_except_for_the_theme()
    {
        await OpenAsync("/docs");
        _ = await Page.EvaluateAsync("() => localPreferences.write([{ path: '/', options: { theme: 'midnight', zoom: 150, editor: 'simple' } }])");
        await DisableAsync();

        // The browser's preferences don't count
        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        Assert.Equal(1, await ZoomAsync(), 3);
        Assert.Equal("midnight", await Page.EvaluateAsync<string>("() => getTheme()"));

        // The switches work, and leave them as they are
        await Page.Locator("#zoom-in-button").ClickAsync();
        await Page.Locator("#simple-view-button").ClickAsync();
        await Expect(Page.Locator("#simple-editor")).ToBeVisibleAsync();
        Assert.Equal(1.1, await ZoomAsync(), 3);
        Assert.Equal("simple", await Page.EvaluateAsync<string>("() => pageOptions.value('editor')"));
        Assert.Equal("""{"theme":"midnight","zoom":150,"editor":"simple"}""", await KeptAsync());
        await Page.EvaluateAsync("() => chooseTheme('light')");
        Assert.Equal("""{"theme":"light","zoom":150,"editor":"simple"}""", await KeptAsync());

        await Page.ReloadAsync();
        await WaitForEditorAsync();
        Assert.Equal(1, await ZoomAsync(), 3);
        Assert.Equal("light", await Page.EvaluateAsync<string>("() => getTheme()"));
    }

    [Fact]
    public async Task What_would_only_be_for_oneself_says_why_it_cant_be_done()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(rwAllow: ["u:alice"], cdAllow: ["u:alice"], configAllow: ["u:alice"])));
        await DisableAsync();
        await OpenAsync("/docs");
        await Page.Locator(".entry-row[data-path='docs/a.md'] .entry-select").ClickAsync();
        // (Once the server's answer is there, the buttons have their shortcuts)
        await Expect(Page.Locator("#selection-clear")).ToHaveAttributeAsync("key", new System.Text.RegularExpressions.Regex(@"\S"));

        // The menu has the focus on what can be chosen
        await Page.Keyboard.PressAsync("Shift+P");
        await ExpectDisabledWithReason(Page.Locator("#selection-pin-group [data-choice=me]"));
        await Expect(Page.Locator("#selection-pin-group [data-choice=everyone]")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.Locator("#pinned-group")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task The_preferences_of_an_entry_show_what_applies_without_those_that_dont_count()
    {
        await OpenAsync("/docs");
        _ = await Page.EvaluateAsync("() => localPreferences.write([{ path: '/docs', options: { zoom: 150 } }])");
        await DisableAsync();
        await OpenAsync("/docs");
        await Expect(Page.Locator("#preferences-button")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("text-success"));

        await OpenAsync("/docs?preferences");
        await Expect(Page.Locator("#preferences-disabled-note")).ToBeVisibleAsync();
        _ = await Page.WaitForFunctionAsync("() => window.monaco && monaco.editor.getModels().some(model => model.uri.path === '/applies.json' "
            + "&& model.getValue().includes('\"zoom\": 100'))");
        await Page.Locator("label[for='layer-local']").ClickAsync();
        _ = await Page.WaitForFunctionAsync("() => window.editor.getValue().includes('\"zoom\": 150')");
    }
}
