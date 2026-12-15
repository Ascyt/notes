using Microsoft.Playwright;

namespace Notes.Tests.Ui;

/// <summary>
/// The options the page applies itself (page-options.ts, local-preferences.ts): what the theme button, the zoom, the two switches of the
/// editor and the download dialog start with, what they keep in the browser, and when they can't be used.
/// </summary>
public sealed class PageOptionsUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator ThemeButton => Page.Locator("#theme-toggle");
    private ILocator ViewButton => Page.Locator("#simple-view-button");
    private ILocator AutoSaveButton => Page.Locator("#autosave-button");
    private ILocator ZoomInButton => Page.Locator("#zoom-in-button");

    private void ConfigureDocs(string options, string forced = "{}")
        => Tree.Config("docs", $$"""
            { "version": "{{Cfg.Version}}", "perms": { "inherit": true }, "gitignore": false, "options": {{options}}, "forcedOptions": {{forced}}, "files": [] }
            """);

    private Task<string> ThemeAsync() => Page.EvaluateAsync<string>("() => getTheme()");

    private async Task ChooseThemeAsync(string theme)
    {
        await ThemeButton.ClickAsync();
        await Page.Locator($"#theme-menu [data-theme-choice='{theme}']").ClickAsync();
    }

    /// <summary>What the browser keeps for "/", as JSON ("null" if nothing).</summary>
    private Task<string> KeptAsync() => Page.EvaluateAsync<string>("() => JSON.stringify(localPreferences.blockOf('/'))");

    private static Task ExpectUsable(ILocator button) => Expect(button).ToHaveAttributeAsync("aria-disabled", "false");

    [Fact]
    public async Task A_choice_on_the_page_comes_before_the_configuration_and_is_kept()
    {
        ConfigureDocs("""{ "theme": "dark", "zoom": 120 }""");
        await OpenAsync("/docs/a.md?edit");
        Assert.Equal("dark", await ThemeAsync());
        Assert.Equal(1.2, await Page.EvaluateAsync<double>("() => editorZoom.factor"), 3);

        await ChooseThemeAsync("light");
        await ZoomInButton.ClickAsync();
        Assert.Equal("light", await ThemeAsync());

        await Page.ReloadAsync();
        Assert.Equal("light", await ThemeAsync());
        Assert.Equal(1.3, await Page.EvaluateAsync<double>("() => editorZoom.factor"), 3);
        Assert.Equal("""{"theme":"light","zoom":130}""", await KeptAsync());
    }

    [Fact]
    public async Task Midnight_is_chosen_with_the_keyboard_and_is_dark_for_what_only_knows_light_and_dark()
    {
        await OpenAsync("/docs");

        // The last theme of the menu
        await Page.Keyboard.PressAsync("Alt+Shift+A");
        await Expect(Page.Locator("#theme-menu")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("ArrowUp");
        await Expect(Page.Locator("#theme-menu [data-theme-choice='midnight']")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.Locator("#theme-menu")).ToBeHiddenAsync();

        await Page.ReloadAsync();
        Assert.Equal("midnight", await ThemeAsync());
        Assert.Equal("dark", await Page.EvaluateAsync<string>("() => document.documentElement.dataset.bsTheme"));
        await Expect(Page.Locator("#theme-menu [data-theme-choice='midnight']")).ToHaveAttributeAsync("aria-pressed", "true");
        Assert.Equal("""{"theme":"midnight"}""", await KeptAsync());
    }

    [Fact]
    public async Task What_the_configuration_forces_cant_be_switched_and_the_button_says_why()
    {
        ConfigureDocs("{}", """{ "theme": "dark", "zoom": 150, "editor": "simple", "autoSave": false }""");
        await OpenAsync("/docs/a.md?edit");

        Assert.Equal("dark", await ThemeAsync());
        await Expect(Page.Locator("#simple-editor")).ToBeVisibleAsync();
        await Expect(Page.Locator("#save-button")).ToBeVisibleAsync();
        foreach (ILocator button in new[] { ThemeButton, ZoomInButton, ViewButton, AutoSaveButton })
            await ExpectDisabledWithReason(button);

        // Nor by the keyboard, in the editor or outside of it
        await ThemeButton.ClickAsync(new LocatorClickOptions { Force = true });
        await ThemeButton.PressAsync("ArrowDown");
        await Expect(Page.Locator("#theme-menu")).ToBeHiddenAsync();
        await Page.Locator("#simple-editor").PressAsync("Control+=");
        Assert.Equal("dark", await ThemeAsync());
        Assert.Equal(1.5, await Page.EvaluateAsync<double>("() => editorZoom.factor"), 3);
        Assert.Equal("null", await KeptAsync());
    }

    [Fact]
    public async Task What_the_address_sets_cant_be_switched_on_that_page_only()
    {
        await OpenAsync("/docs/a.md?edit&editor=simple&autoSave=false&zoom=150");
        await Expect(Page.Locator("#simple-editor")).ToBeVisibleAsync();
        foreach (ILocator button in new[] { ZoomInButton, ViewButton, AutoSaveButton })
            await ExpectDisabledWithReason(button);
        await ExpectUsable(ThemeButton);

        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        foreach (ILocator button in new[] { ZoomInButton, ViewButton, AutoSaveButton })
            await ExpectUsable(button);
    }

    [Fact]
    public async Task Auto_save_that_is_set_to_on_can_still_be_started_with_a_restored_draft()
    {
        await OpenAsync("/docs/a.md?edit&autosave=false");
        await WaitForEditorAsync();
        await Page.Keyboard.TypeAsync("typed ");
        _ = await Page.WaitForFunctionAsync("() => localStorage.getItem('notes.draft:/docs/a.md') !== null");

        ConfigureDocs("{}", """{ "autoSave": true }""");
        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        // Private until it is started by hand, after which it can't be turned off
        await Expect(AutoSaveButton).ToHaveAttributeAsync("aria-disabled", "false");
        await AutoSaveButton.ClickAsync();
        await ExpectDisabledWithReason(AutoSaveButton);
        // (Written a moment later, by the app's clock)
        await MoveClockUntilAsync(() => Task.FromResult(Tree.Read("docs/a.md").Contains("typed ")));
        Assert.Contains("typed ", Tree.Read("docs/a.md"));
    }

    [Fact]
    public async Task Where_auto_save_is_forced_off_the_link_to_the_current_state_shows_it_without_the_draft()
    {
        ConfigureDocs("{}", """{ "autoSave": false }""");
        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        await Page.Keyboard.TypeAsync("typed ");
        _ = Tree.File("docs/a.md", "changed meanwhile");
        await Page.Locator("#save-button").ClickAsync();

        ILocator link = ToastOf("danger").Locator("a");
        IPage current = await Context.RunAndWaitForPageAsync(() => link.ClickAsync());
        _ = await current.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        Assert.Equal("changed meanwhile", await current.EvaluateAsync<string>("() => window.editor.getValue()"));
    }

    [Fact]
    public async Task The_choices_kept_before_there_were_options_are_taken_along_once()
    {
        await OpenAsync("/docs");
        _ = await Page.EvaluateAsync("""
            () => {
                localPreferences.write([{ path: '/', options: { editor: 'code' } }]);
                localStorage.setItem('theme', 'dark');
                localStorage.setItem('notes.editorZoom', '3');
                localStorage.setItem('notes.simpleEditor', 'true');
                localStorage.setItem('notes.autoSave', 'true');
                localStorage.setItem('notes.archive-options', '{"format":"zip","level":"store"}');
            }
            """);

        await Page.ReloadAsync();

        Assert.Equal("dark", await ThemeAsync());
        // The local preference for the editor was there already, and auto-save is on anyway
        Assert.Equal("""{"editor":"code","theme":"dark","zoom":130,"downloadArchive":{"filetype":"zip","compressionLevel":0}}""", await KeptAsync());
        Assert.Null(await Page.EvaluateAsync<string?>("() => localStorage.getItem('theme')"));
    }

    [Fact]
    public async Task The_download_dialog_starts_with_the_options_and_keeps_only_what_is_chosen_otherwise()
    {
        ConfigureDocs("""{ "downloadArchive": { "filetype": "zip" } }""", """{ "downloadArchive": { "compressionLevel": 0 } }""");
        await OpenAsync("/docs");
        await Page.Locator("#download-button").ClickAsync();

        await Expect(Page.Locator("#archive-format-zip")).ToBeCheckedAsync();
        await Expect(Page.Locator("#archive-compression")).ToHaveValueAsync("store");
        await Expect(Page.Locator("#archive-compression")).ToBeDisabledAsync();
        await Expect(Page.Locator("#archive-compression-reason")).ToBeVisibleAsync();
        await Expect(Page.Locator("#archive-format-reason")).ToBeHiddenAsync();

        _ = await Page.RunAndWaitForDownloadAsync(() => Page.Locator("#archive-confirm").ClickAsync());
        Assert.Equal("null", await KeptAsync());

        // The lowest level is the other format's, too
        await Page.Locator("#download-button").ClickAsync();
        await Page.Locator("label[for='archive-format-7z']").ClickAsync();
        await Expect(Page.Locator("#archive-compression")).ToHaveValueAsync("min");
        _ = await Page.RunAndWaitForDownloadAsync(() => Page.Locator("#archive-confirm").ClickAsync());
        Assert.Equal("""{"downloadArchive":{"filetype":"7z"}}""", await KeptAsync());
    }

    [Fact]
    public async Task A_phone_gets_the_simple_editor_unless_something_sets_another()
    {
        await using IBrowserContext phone = await Fixture.Browser!.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Fixture.BaseUrl,
            ExtraHTTPHeaders = new Dictionary<string, string> { [TestUser.HeaderName] = Users.Alice.ToHeader()! },
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
            HasTouch = true,
            IsMobile = true
        });
        IPage page = await phone.NewPageAsync();

        _ = await page.GotoAsync("/docs/a.md?edit");
        await Expect(page.Locator("#simple-editor")).ToBeVisibleAsync();

        _ = await page.GotoAsync("/docs/a.md?edit&editor=code");
        await Expect(page.Locator("#simple-editor")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task The_preferences_page_follows_what_is_switched_on_it()
    {
        await OpenAsync("/?preferences");
        await WaitForEditorAsync();
        await Page.Locator("label[for='layer-local']").ClickAsync();
        string other = await ThemeAsync() == "dark" ? "light" : "dark";

        await ChooseThemeAsync(other);

        _ = await Page.WaitForFunctionAsync("theme => window.editor.getValue().includes('\"theme\": \"' + theme + '\"')", other);
        _ = await Page.WaitForFunctionAsync("theme => monaco.editor.getModels().some(model => model.uri.path === '/applies.json' "
            + "&& model.getValue().includes('\"theme\": \"' + theme + '\"'))", other);
    }
}
