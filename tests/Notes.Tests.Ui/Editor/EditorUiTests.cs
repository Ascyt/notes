using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>The editor of a file: typing and saving, its two views and their zoom, and a file that can't be changed (FileView.ts).</summary>
public sealed class EditorUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator SaveButton => Page.Locator("#save-button");

    [Fact]
    public async Task Typing_and_saving_with_ctrl_s()
    {
        // Saved by hand (with auto-save, Save is hidden). A file of its own: the app keeps the text of one that a test before edited live for
        // a while, and would only write it by its clock
        _ = Tree.File("docs/typed.md", "a");
        await OpenAsync("/docs/typed.md?edit&autosave=false");
        await WaitForEditorAsync();
        await Expect(SaveButton).ToHaveAttributeAsync("aria-disabled", "true");

        await Page.Keyboard.PressAsync("Control+End");
        await Page.Keyboard.TypeAsync(" and more");
        await Expect(SaveButton).ToHaveAttributeAsync("aria-disabled", "false");
        await Page.Keyboard.PressAsync("Control+s");

        await Eventually(() => Tree.Read("docs/typed.md") == "a and more", "the file is saved");
        await Expect(SaveButton).ToHaveAttributeAsync("aria-disabled", "true");
        await ExpectDisabledWithReason(SaveButton);
    }

    [Fact]
    public async Task The_simple_view_is_remembered_and_saves()
    {
        // (A file of its own: the app keeps the text of one that a test before edited live for a while)
        _ = Tree.File("docs/simple.md", "a");
        await OpenAsync("/docs/simple.md?edit&autosave=false");
        await WaitForEditorAsync();
        await Expect(Page.Locator("#simple-editor")).ToBeHiddenAsync();

        // Monaco's contents come along, and so do the changes made in the simple view
        await Page.Locator("#simple-view-button").ClickAsync();
        await Expect(Page.Locator("#editor")).ToBeHiddenAsync();
        await ExpectSimpleTextAsync("a");
        await Expect(Page.Locator("#simple-view-button")).ToHaveAttributeAsync("data-leads-to", "code");
        await SimpleEditor.FillAsync("a and more");
        await Expect(SaveButton).ToHaveAttributeAsync("aria-disabled", "false");
        await SaveButton.ClickAsync();
        await Eventually(() => Tree.Read("docs/simple.md") == "a and more", "the file is saved");
        await Expect(SaveButton).ToHaveAttributeAsync("aria-disabled", "true");

        // The choice is kept for the next page
        await OpenAsync("/docs/simple.md?edit&autosave=false");
        await ExpectSimpleTextAsync("a and more");
        await Expect(Page.Locator("#editor")).ToBeHiddenAsync();

        await SimpleEditor.FillAsync("changed");
        await Page.Locator("#simple-view-button").ClickAsync();
        await WaitForEditorAsync();
        await Expect(Page.Locator("#simple-editor")).ToBeHiddenAsync();
        await Expect(Page.Locator("#simple-view-button")).ToHaveAttributeAsync("data-leads-to", "simple");
        _ = await Page.WaitForFunctionAsync("() => window.editor.getValue() === 'changed'");
        await Expect(SaveButton).ToHaveAttributeAsync("aria-disabled", "false");
    }

    [Fact]
    public async Task Zooming_is_shared_by_both_views_kept_and_stops_at_its_limit()
    {
        const string MonacoFontSize = "() => window.editor.getOption(monaco.editor.EditorOption.fontSize)";
        const string SimpleFontSize = "() => parseFloat(getComputedStyle(document.getElementById('simple-editor')).fontSize)";
        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        double usualMonacoSize = await Page.EvaluateAsync<double>(MonacoFontSize);

        await Page.Locator("#zoom-in-button").ClickAsync();
        Assert.True(await Page.EvaluateAsync<double>(MonacoFontSize) > usualMonacoSize);

        // The simple view has the same zoom
        double usualSimpleSize = await Page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.documentElement).fontSize)");
        await Page.Locator("#simple-view-button").ClickAsync();
        Assert.True(await Page.EvaluateAsync<double>(SimpleFontSize) > usualSimpleSize);

        // Kept for the next page, and back to the usual size with Ctrl+0 inside the editor
        await OpenAsync("/docs/a.md?edit");
        Assert.True(await Page.EvaluateAsync<double>(SimpleFontSize) > usualSimpleSize);
        await SimpleEditor.FocusAsync();
        await Page.Keyboard.PressAsync("Control+0");
        Assert.Equal(usualSimpleSize, await Page.EvaluateAsync<double>(SimpleFontSize));

        // Zooming out as far as it goes disables the button, with the reason
        _ = await Page.EvaluateAsync("() => { while (editorZoom.canZoomOut) editorZoom.zoomOut(); }");
        await ExpectDisabledWithReason(Page.Locator("#zoom-out-button"));
        await Expect(Page.Locator("#zoom-in-button")).ToHaveAttributeAsync("aria-disabled", "false");
    }

    [Fact]
    public async Task A_file_alice_may_not_change_is_read_only_and_save_says_why()
    {
        // (Markdown that can't be changed is only shown rendered)
        Tree.Config("readonly", Cfg.Folder(Cfg.Perms(rwReadOnly: ["g:team"])));
        _ = Tree.File("readonly/view.txt", "view");
        await OpenAsync("/readonly/view.txt");
        await WaitForEditorAsync();

        await ExpectDisabledWithReason(SaveButton);
        await Page.Keyboard.TypeAsync("changed");
        await Page.Keyboard.PressAsync("Control+s");
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Equal("view", await Page.EvaluateAsync<string>("() => window.editor.getValue()"));
        Assert.Equal("view", Tree.Read("readonly/view.txt"));
    }

    [Fact]
    public async Task Bob_gets_no_buttons_that_change_things()
    {
        IBrowserContext bob = await NewContextAsync(Users.Bob);
        IPage page = await bob.NewPageAsync();
        _ = await page.GotoAsync("/docs/a.md");

        await Assertions.Expect(page.Locator("#download-button")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#save-button")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#rename-input")).ToHaveAttributeAsync("readonly", "");
        await bob.DisposeAsync();
    }

    [Fact]
    public async Task Html_in_a_note_is_text_in_the_editor_and_never_runs()
    {
        const string evil = "</script><script>window.pwned = 1</script><img src=x onerror=\"window.pwned = 2\">";
        _ = Tree.File("docs/evil.md", evil);

        await OpenAsync("/docs/evil.md?edit");
        await WaitForEditorAsync();

        Assert.Equal(evil, await Page.EvaluateAsync<string>("() => window.editor.getValue()"));
        Assert.True(await Page.EvaluateAsync<bool>("() => window.pwned === undefined"));
    }
}
