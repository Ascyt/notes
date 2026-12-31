using Microsoft.Playwright;

namespace Notes.Tests.Ui.Keywords;

/// <summary>The dialog of the keywords of an entry (_KeywordsModal.cshtml), in the pages it opens over.</summary>
public sealed class KeywordsDialogUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Dialog => Page.Locator("#keywords-modal");
    private ILocator Names => Dialog.Locator("[data-names] code");
    private ILocator Save => Dialog.Locator("[data-save]");

    private ILocator Part(string key) => Dialog.Locator($"[data-part='{key}']");

    private void Permit() => Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(keywordsAllow: ["u:alice"], keywordsReadonly: ["u:bob"])));

    /// <summary>With its shortcut, once its code editors are there.</summary>
    private async Task OpenDialogAsync(int editors)
    {
        await Page.Keyboard.PressAsync("k");
        await Expect(Dialog.Locator(".monaco-editor .view-lines")).ToHaveCountAsync(editors);
    }

    private Task SetAsync(string part, string text)
        => Page.EvaluateAsync("([part, text]) => monaco.editor.getModels().find(model => model.uri.path === `/keywords/${part}.json`).setValue(text)",
            new[] { part, text });

    [Fact]
    public async Task The_parts_of_a_directory_are_changed_checked_and_saved()
    {
        Permit();
        Tree.Keywords("", Cfg.Keywords("\"default\": { \"namePrefix\": \"@\" }"));
        await OpenAsync("/docs");
        await Expect(Page.Locator("#keywords-button")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("text-body"));
        await OpenDialogAsync(3);
        await ExpectDisabledWithReason(Save);

        // How they are written follows what is typed, also while that isn't finished
        await SetAsync("keywords", "[{ \"name\": \"docs\" }, /* \"//\" */ { \"name\": \"Hey!\" }, { \"name\": \"d//x\", \"inherit\": false, \"requireExplicitTag\": true }]");
        await Expect(Names).ToHaveTextAsync(["@docs", "<@Hey!>", "<d//x>"]);
        await SetAsync("keywords", "[{ \"name\": \"docs\" }, ");
        await Expect(Names).ToHaveCountAsync(3);

        await Page.Keyboard.PressAsync("Control+s");
        await Expect(Part("keywords").Locator("[data-problem]")).ToContainTextAsync("Not valid JSON");
        Assert.Null(Tree.ReadKeywords("docs"));

        await SetAsync("keywords", "[{ \"name\": \"docs\" }]");
        await SetAsync("default", "{ \"type\": \"link\" }");
        await Save.ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        await Expect(ToastOf("success")).ToBeVisibleAsync();
        await Expect(Page.Locator("#keywords-button")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("text-success"));
        Assert.Contains("\"default\": { \"type\": \"link\" }", Tree.ReadKeywords("docs"));

        // Opened again (its editors are new ones), it has what was saved; what isn't is asked about
        await OpenDialogAsync(3);
        await Expect(Names).ToHaveTextAsync(["@docs"]);
        await SetAsync("default", "");
        bool leaves = false;
        int asked = 0;
        Page.Dialog += async (_, dialog) =>
        {
            asked++;
            await (leaves ? dialog.AcceptAsync() : dialog.DismissAsync());
        };
        await Dialog.Locator(".btn-close").ClickAsync();
        await Expect(Dialog).ToBeVisibleAsync();
        leaves = true;
        await Dialog.Locator(".btn-close").ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        Assert.Equal(2, asked);
        Assert.Equal(0, await Page.EvaluateAsync<int>("() => monaco.editor.getModels().length"));
    }

    [Fact]
    public async Task The_usable_keywords_are_fetched_once_they_are_opened()
    {
        Permit();
        Tree.Keywords("docs", Cfg.Keywords("", ("a.md", """{ "name": "@a", "requireExplicitTag": true }""")));
        int fetched = 0;
        Page.Request += (_, request) => fetched += request.Url.Contains("fragment=usable-keywords") ? 1 : 0;
        await OpenAsync("/docs");
        await OpenDialogAsync(3);
        ILocator list = Dialog.Locator("[data-usable]");
        await Expect(list.Locator("> summary")).ToBeVisibleAsync();
        Assert.Equal(0, fetched);

        await list.Locator("> summary").ClickAsync();
        await Expect(list.Locator("li.usable-keyword")).ToHaveCountAsync(1);
        await Expect(list.Locator("code")).ToHaveTextAsync("<@a>");
        await Expect(list.Locator("code")).ToBeInViewportAsync();
        // Folding it and opening it again (with its shortcut) doesn't fetch it again
        await list.Locator("> summary").ClickAsync();
        await Expect(list.Locator("code")).ToBeHiddenAsync();
        await Page.Keyboard.PressAsync("Alt+u");
        await Expect(list.Locator("code")).ToBeVisibleAsync();
        Assert.Equal(1, fetched);
    }

    [Theory]
    [InlineData("/docs")] // (a page without a rendered file, which has nothing for the cards at first)
    [InlineData("/docs/a.md")]
    public async Task Pointing_at_the_entry_of_a_usable_keyword_shows_its_card_over_the_dialog(string address)
    {
        Permit();
        Tree.File("people/family/john.md", "# John Doe\n\nGardener, $x^2$\n");
        Tree.Dir("people/pets");
        Tree.Keywords("people/family", Cfg.Keywords("", ("john.md", """{ "name": "@john" }""")));
        Tree.Keywords("people", Cfg.Keywords("", ("pets", "")));
        Tree.Keywords("people/pets", Cfg.Keywords("\"keywords\": [{ \"name\": \"@pets\" }]"));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/people\", \"recursive\": true }]"));
        await OpenAsync(address);
        for (int i = 0; i < 2; i++) // (also in a dialog that is opened again)
        {
            await OpenDialogAsync(address == "/docs" ? 3 : 1);
            await Page.Keyboard.PressAsync("Alt+u");
            ILocator fold = Dialog.Locator("details[data-directory='people'] details[data-directory='family']");
            ILocator entry = fold.Locator("a", new LocatorLocatorOptions { HasTextString = "John Doe" });
            ILocator card = Page.Locator("#reference-card");

            // (Until the script is there, pointing does nothing: it is pointed at again)
            await Expect(entry).ToBeVisibleAsync();
            await Page.WaitForFunctionAsync("() => !!window.markdownRendering");
            await entry.HoverAsync();
            await Expect(card).ToContainTextAsync("Gardener");
            await Expect(card.Locator(".katex")).ToHaveCountAsync(1);
            Assert.True(await card.EvaluateAsync<bool>("card => +getComputedStyle(card).zIndex > +getComputedStyle(document.getElementById('keywords-modal')).zIndex"));

            // Escape closes the card first. A directory has none
            await Page.Keyboard.PressAsync("Escape");
            await Expect(card).ToHaveCountAsync(0);
            await Expect(Dialog).ToBeVisibleAsync();
            await Dialog.Locator("a", new LocatorLocatorOptions { HasTextString = "pets" }).HoverAsync();
            await Page.WaitForTimeoutAsync(400);
            await Expect(card).ToHaveCountAsync(0);

            // Folded away, it isn't seen
            await fold.Locator("summary").ClickAsync();
            await Expect(entry).ToBeHiddenAsync();
            await Dialog.Locator(".btn-close").ClickAsync();
            await Expect(Dialog).ToHaveCountAsync(0);
        }
    }

    [Fact]
    public async Task It_leads_to_the_file_as_text_which_is_saved_there()
    {
        Permit();
        await OpenAsync("/docs");
        await OpenDialogAsync(3);
        await SetAsync("keywords", "[{ \"name\": \"lost\" }]");
        await Expect(Save).ToBeEnabledAsync();
        bool leaves = false;
        int asked = 0;
        Page.Dialog += async (_, dialog) =>
        {
            asked++;
            await (leaves ? dialog.AcceptAsync() : dialog.DismissAsync());
        };

        // What isn't saved is asked about
        await Dialog.Locator("[data-as-text]").ClickAsync();
        await Page.WaitForTimeoutAsync(300);
        await Expect(Dialog).ToBeVisibleAsync();
        Assert.Equal(1, asked);
        leaves = true;
        await Dialog.Locator("[data-as-text]").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/docs\\?keywords$"));
        await WaitForEditorAsync();
        await Page.EvaluateAsync("() => window.editor.setValue(window.editor.getValue().replace('\"keywords\": []', '\"keywords\": [{ \"name\": \"C#\" }]'))");
        await Page.Locator("#save-button").ClickAsync();
        await Expect(Page.Locator("#config-errors")).ToContainTextAsync("keywords[0].name");
        await Page.EvaluateAsync("() => window.editor.setValue(window.editor.getValue().replace('C#', 'csharp'))");
        await Page.Locator("#save-button").ClickAsync();
        await ExpectDisabledWithReason(Page.Locator("#save-button"));
        Assert.Contains("{ \"name\": \"csharp\" }", Tree.ReadKeywords("docs"));
        Assert.DoesNotContain("lost", Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task Over_the_editor_of_a_file_it_leaves_that_as_it_is()
    {
        Permit();
        Tree.Keywords("docs", Cfg.Keywords("\"default\": { \"namePrefix\": \"@\" }"));
        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        await Page.Locator("#keywords-button").ClickAsync();
        await Expect(Dialog.Locator(".monaco-editor .view-lines")).ToHaveCountAsync(2);

        // The default values can't be typed into, and the file's text isn't what Ctrl+S saves here
        Assert.True(await Page.EvaluateAsync<bool>("""
            () => monaco.editor.getEditors().find(editor => editor.getModel().uri.path === '/keywords/default.json')
                .getOption(monaco.editor.EditorOption.readOnly)
            """));
        await SetAsync("keywords", "[{ \"name\": \"a\" }]");
        await Page.Keyboard.PressAsync("Control+s");
        await Expect(Dialog).ToHaveCountAsync(0);
        Assert.Contains("[{ \"name\": \"a\" }]", Tree.ReadKeywords("docs"));
        Assert.Equal("a", Tree.Read("docs/a.md"));
        Assert.Equal("a", await Page.EvaluateAsync<string>("() => window.editor.getValue()"));
    }

    [Fact]
    public async Task With_the_simple_editor_it_has_code_editors_too()
    {
        Permit();
        await OpenAsync("/docs/a.md?editor=simple");
        await Page.Locator("#keywords-button").ClickAsync();
        await Expect(Dialog.Locator(".monaco-editor .view-lines")).ToHaveCountAsync(1);
        await SetAsync("keywords", "[{ \"name\": \"a\" }]");
        await Expect(Names).ToHaveTextAsync(["a"]);
        await Save.ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        Assert.Contains("[{ \"name\": \"a\" }]", Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task What_can_be_written_is_listed_below_each_part()
    {
        Permit();
        await OpenAsync("/docs/a.md");
        await OpenDialogAsync(1);
        ILocator documentation = Dialog.Locator("[data-documented-properties]");
        // (The default values are only shown here, not changed)
        await Expect(documentation).ToHaveCountAsync(1);
        await Expect(documentation.Locator("ul").First).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("Alt+1");
        await Expect(documentation.Locator("[data-property] > code")).ToHaveTextAsync(["name", "inherit", "type", "title", "includeWhitespace", "requireExplicitTag",
            "color", "editorColor", "previewColor", "inplaceColor"]);
        await Expect(documentation.Locator("ul").First).ToBeVisibleAsync();
        await Expect(documentation.Locator("[data-type]").First).ToHaveTextAsync("array of object");
    }

    [Fact]
    public async Task A_part_that_is_not_set_starts_with_a_skeleton_which_is_nothing_until_it_is_filled_in()
    {
        Permit();
        await OpenAsync("/docs");
        await OpenDialogAsync(3);
        // (Ready to type into, and nothing that would have to be saved)
        await ExpectDisabledWithReason(Save);
        await Page.Keyboard.TypeAsync("team");
        await Expect(Names).ToHaveTextAsync(["team"]);
        await Save.ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);

        string saved = Tree.ReadKeywords("docs")!;
        Assert.Contains("{ \"name\": \"team\" }", saved);
        // The others are still not set, and "none" is still something else than nothing
        Assert.Contains("\"default\": null", saved);
        Assert.Contains("\"includeFrom\": null", saved);
        await OpenDialogAsync(3);
        await SetAsync("includeFrom", "[]");
        await Save.ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        Assert.Contains("\"includeFrom\": []", Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task Who_may_only_see_them_can_not_type()
    {
        Permit();
        Tree.Keywords("docs", Cfg.Keywords("\"keywords\": [{ \"name\": \"docs\" }]"));
        IBrowserContext bob = await NewContextAsync(Users.Bob);
        IPage page = await bob.NewPageAsync();
        _ = await page.GotoAsync("/docs");
        await page.Keyboard.PressAsync("k");
        ILocator dialog = page.Locator("#keywords-modal");
        await Expect(dialog.Locator(".monaco-editor .view-lines")).ToHaveCountAsync(1);
        await Expect(dialog.Locator("[data-save]")).ToHaveCountAsync(0);
        await Expect(dialog.Locator("[data-names] code")).ToHaveTextAsync(["docs"]);
        Assert.True(await page.EvaluateAsync<bool>("() => monaco.editor.getEditors()[0].getOption(monaco.editor.EditorOption.readOnly)"));
        await bob.DisposeAsync();
    }
}
