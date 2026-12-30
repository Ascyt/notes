using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>The row of icons above the editor of a file (_EditorToolbar.cshtml), in both editors, and the help of the editor.</summary>
public sealed partial class EditorToolbarUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Tool(string name) => Page.Locator($"[data-markdown-tool='{name}']");

    // A file of its own each time, as one that was edited live is kept for a while
    private async Task OpenEditorAsync(string contents, bool isSimple, string extension = ".md")
    {
        string path = "docs/toolbar-" + Guid.NewGuid().ToString("N") + extension;
        _ = Tree.File(path, contents);
        await OpenAsync($"/{path}?edit&editor={(isSimple ? "simple" : "code")}");
        if (!isSimple)
            await WaitForEditorAsync();
    }

    private Task SelectAsync(int start, int end)
        => Page.EvaluateAsync("([start, end]) => shownEditor.apply({ edits: [], selection: { start, end } })", new[] { start, end });

    private Task<string> TextAsync() => Page.EvaluateAsync<string>("() => shownEditor.read().text");

    private Task<int[]> SelectionAsync()
        => Page.EvaluateAsync<int[]>("() => { const { selection } = shownEditor.read(); return [selection.start, selection.end]; }");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_button_and_its_shortcut_switch_the_markup_on_and_off_and_one_undo_takes_it_back(bool isSimple)
    {
        await OpenEditorAsync("one word\ntwo", isSimple);
        await SelectAsync(4, 8);

        await Tool("bold").ClickAsync();
        Assert.Equal("one **word**\ntwo", await TextAsync());
        Assert.Equal(new[] { 4, 12 }, await SelectionAsync());
        await Expect(Tool("bold")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Tool("bold")).ToHaveClassAsync(TextSuccess());

        await Page.Keyboard.PressAsync("Control+z");
        Assert.Equal("one word\ntwo", await TextAsync());
        await Expect(Tool("bold")).ToHaveAttributeAsync("aria-pressed", "false");

        // Several edits at once are one step too
        await SelectAsync(0, 12);
        await Page.Keyboard.PressAsync("Control+Shift+Digit8");
        Assert.Equal("- one word\n- two", await TextAsync());
        await Page.Keyboard.PressAsync("Control+z");
        Assert.Equal("one word\ntwo", await TextAsync());
    }

    [Fact]
    public async Task Typing_goes_on_between_the_marks_and_past_them_with_the_same_shortcut()
    {
        await OpenEditorAsync("", isSimple: true);
        await SimpleEditor.FocusAsync();

        await Page.Keyboard.PressAsync("Control+b");
        await Page.Keyboard.TypeAsync("bold");
        await Page.Keyboard.PressAsync("Control+b");
        await Page.Keyboard.TypeAsync(" not");

        Assert.Equal("**bold** not", await TextAsync());
    }

    [Fact]
    public async Task Line_breaks_of_windows_stay_and_the_places_are_right()
    {
        await OpenEditorAsync("one\r\ntwo\r\nthree", isSimple: false);
        await SelectAsync(8, 13);

        await Page.Keyboard.PressAsync("Control+i");

        Assert.Equal("one\ntwo\n*three*", await TextAsync());
        Assert.Equal(new[] { 8, 15 }, await SelectionAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task In_a_code_block_marks_are_disabled_with_a_reason_but_the_block_can_be_taken_away(bool isSimple)
    {
        await OpenEditorAsync("```\ncode\n```", isSimple);
        await SelectAsync(6, 6);

        await ExpectDisabledWithReason(Tool("bold"));
        await ExpectDisabledWithReason(Page.Locator("#insert-menu-button"));
        await Page.Keyboard.PressAsync("Control+b");
        Assert.Equal("```\ncode\n```", await TextAsync());

        await Tool("code-block").ClickAsync();
        Assert.Equal("code", await TextAsync());
        await Expect(Tool("bold")).ToHaveAttributeAsync("aria-disabled", "false");
    }

    [Fact]
    public async Task The_menus_write_and_are_green_for_what_is_in_them_also_on_a_phone()
    {
        await Page.SetViewportSizeAsync(375, 800);
        await OpenEditorAsync("title", isSimple: true);
        await SelectAsync(2, 2);

        await Page.Locator("#headings-menu-button").ClickAsync();
        await Tool("heading-2").ClickAsync();
        Assert.Equal("## title", await TextAsync());
        await Expect(Page.Locator("#headings-menu-button")).ToHaveClassAsync(TextSuccess());

        await SelectAsync(8, 8);
        await Page.Locator("#insert-menu-button").ClickAsync();
        await Tool("line").ClickAsync();
        Assert.Equal("## title\n\n---\n\n", await TextAsync());
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), "the page doesn't scroll sideways");
    }

    [Fact]
    public async Task A_shortcut_writes_nothing_into_the_text_while_the_name_is_edited()
    {
        await OpenEditorAsync("text", isSimple: true);
        await Page.Locator("#rename-input").FocusAsync();

        await Page.Keyboard.PressAsync("Control+b");

        Assert.Equal("text", await TextAsync());
    }

    [Fact]
    public async Task Another_text_file_has_the_row_without_markup()
    {
        await OpenEditorAsync("text", isSimple: true, ".txt");

        await Expect(Page.Locator("#zoom-in-button")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-markdown-tool]")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task The_help_is_about_the_editor_that_is_shown_and_gives_the_focus_back()
    {
        await OpenEditorAsync("text", isSimple: true);
        await SimpleEditor.FocusAsync();
        await Page.Keyboard.PressAsync("Control+F1");

        ILocator help = Page.Locator("#editor-help-modal");
        await Expect(help).ToBeVisibleAsync();
        await Expect(help.GetByText("Ctrl+Z", new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await Expect(help.GetByText("Ctrl+G", new LocatorGetByTextOptions { Exact = true })).ToHaveCountAsync(0);

        // What can be written is there to be opened
        ILocator syntax = help.GetByText("@johndoe$title", new LocatorGetByTextOptions { Exact = true });
        await Expect(syntax).ToBeHiddenAsync();
        await help.Locator("summary").Nth(1).ClickAsync();
        await Expect(syntax).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");
        await Expect(help).ToHaveCountAsync(0);
        await Expect(SimpleEditor).ToBeFocusedAsync();
    }

    [GeneratedRegex(@"\btext-success\b")]
    private static partial Regex TextSuccess();
}
