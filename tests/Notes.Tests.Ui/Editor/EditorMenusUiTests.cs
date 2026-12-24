using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>The menus of the editor toolbar with the keyboard only (_EditorToolbar.ts).</summary>
public sealed class EditorMenusUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private async Task OpenEditorAsync(string marked, string editor)
    {
        string path = "docs/menus-" + Guid.NewGuid().ToString("N") + ".md";
        _ = Tree.File(path, marked.Replace("|", ""));
        await OpenAsync($"/{path}?edit&editor={editor}");
        if (editor == "code")
            await WaitForEditorAsync();
        await MoveToAsync(marked.IndexOf('|'));
    }

    private async Task MoveToAsync(int offset)
        => await Page.EvaluateAsync("at => { shownEditor.apply({ edits: [], selection: { start: at, end: at } }); shownEditor.focus(); }", offset);

    private async Task<string> TextAsync() => await Page.EvaluateAsync<string>("() => shownEditor.read().text");

    private ILocator Tool(string name) => Page.Locator($"[data-markdown-tool={name}]");

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task The_insert_menu_opens_with_its_first_item_and_enter_writes_it(string editor)
    {
        await OpenEditorAsync("|", editor);

        await Page.Keyboard.PressAsync("Alt+Shift+I");
        await Expect(Tool("table")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Expect(Tool("line")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowUp");
        await Expect(Tool("table")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("next");

        await Expect(Tool("line")).ToBeHiddenAsync();
        // (No line break of the Enter that chose the item)
        Assert.Equal("---\n\nnext", await TextAsync());
    }

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task Escape_leads_back_to_the_text(string editor)
    {
        await OpenEditorAsync("a|b", editor);

        await Page.Keyboard.PressAsync("Alt+Shift+I");
        await Expect(Tool("table")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Tool("table")).ToBeHiddenAsync();
        await Page.Keyboard.TypeAsync("x");

        Assert.Equal("axb", await TextAsync());
    }

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task The_heading_shortcut_takes_a_heading_away_and_opens_the_menu_elsewhere(string editor)
    {
        await OpenEditorAsync("### tit|le\n\ntext", editor);

        await Page.Keyboard.PressAsync("Control+Shift+H");
        Assert.Equal("title\n\ntext", await TextAsync());
        await Expect(Tool("heading-1")).ToBeHiddenAsync();

        // Nothing above it that is a heading
        await Page.Keyboard.PressAsync("Control+Shift+H");
        await Expect(Tool("heading-1")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("## title\n\ntext", await TextAsync());

        // At the level of the section
        await MoveToAsync("## title\n\nte".Length);
        await Page.Keyboard.PressAsync("Control+Shift+H");
        await Expect(Tool("heading-2")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("## title\n\n## text", await TextAsync());
    }

    [Fact]
    public async Task Holding_right_control_shows_the_shortcuts_of_an_open_menu()
    {
        await OpenEditorAsync("|text", "code");
        await Page.Keyboard.PressAsync("Control+Shift+H");
        await Expect(Tool("heading-1")).ToBeFocusedAsync();

        await Page.Keyboard.DownAsync("ControlRight");

        await Expect(Page.Locator(".key-hint").GetByText("⎈⇧1", new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await Page.Keyboard.UpAsync("ControlRight");
        await Expect(Tool("heading-1")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task In_code_the_shortcuts_of_the_menus_do_nothing()
    {
        await OpenEditorAsync("```\nco|de\n```", "code");
        await Expect(Page.Locator("#insert-menu-button")).ToHaveAttributeAsync("aria-disabled", "true");

        await Page.Keyboard.PressAsync("Alt+Shift+I");
        await Page.Keyboard.PressAsync("Control+Shift+H");

        await Expect(Tool("table")).ToBeHiddenAsync();
        await Expect(Tool("heading-1")).ToBeHiddenAsync();
        Assert.Equal("```\ncode\n```", await TextAsync());
    }

    [Fact]
    public async Task About_has_a_shortcut_that_leaves_f1_to_the_entry()
    {
        await OpenAsync("/docs");

        await Page.Keyboard.PressAsync("Alt+F1");

        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/_/About$"));
    }
}
