namespace Notes.Tests.Ui.Editor;

/// <summary>Enter goes on with a list of a Markdown file, and Tab indents its items (markdown-lists.ts), in both editors.</summary>
public sealed class ListContinuationUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    // The simple view (which the browser keeps once chosen), with the cursor at the end of the text
    // A file of its own each time: the app keeps one that was edited live for a while after its page is gone, so a test could be shown the text
    // of the one before
    private static string NewPath(string extension = ".md") => "docs/list-" + Guid.NewGuid().ToString("N") + extension;

    private async Task OpenSimpleViewAsync(string contents, string extension = ".md")
    {
        string path = NewPath(extension);
        _ = Tree.File(path, contents);
        await OpenAsync("/" + path + "?edit");
        _ = await Page.EvaluateAsync("() => { if (document.getElementById('simple-editor').hidden) toggleSimpleView(); }");
        await Page.Locator("#simple-editor").FocusAsync();
        _ = await Page.EvaluateAsync("() => { const field = document.getElementById('simple-editor'); field.setSelectionRange(field.value.length, field.value.length); }");
    }

    private async Task<string> SimpleValueAsync()
        => await Page.EvaluateAsync<string>("() => document.getElementById('simple-editor').value");

    [Theory]
    [InlineData("  - item", "  - item\n  - next")]
    [InlineData("* item", "* item\n* next")]
    [InlineData("9. item", "9. item\n10. next")]
    [InlineData("1) item", "1) item\n2) next")]
    [InlineData("- [x] done", "- [x] done\n- [ ] next")]
    public async Task Enter_in_a_list_starts_the_next_item(string line, string expected)
    {
        await OpenSimpleViewAsync(line);

        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("next");

        Assert.Equal(expected, await SimpleValueAsync());
    }

    [Theory]
    [InlineData("- item\n- ", "- item\n")]
    [InlineData("- item\n  - ", "- item\n  ")]
    [InlineData("- item\n\t- ", "- item\n\t")]
    [InlineData("\t\t- ", "\t\t")]
    [InlineData("- ", "")]
    [InlineData("\t2. ", "\t")]
    [InlineData("\t- [ ] ", "\t")]
    public async Task Enter_on_an_empty_item_takes_its_bullet_away_and_keeps_its_indent(string text, string expected)
    {
        await OpenSimpleViewAsync(text);

        await Page.Keyboard.PressAsync("Enter");

        Assert.Equal(expected, await SimpleValueAsync());
    }

    [Fact]
    public async Task A_second_enter_takes_away_the_bullet_the_first_one_made_also_between_other_items()
    {
        await OpenSimpleViewAsync("\t- one\n\t- three");
        _ = await Page.EvaluateAsync("() => document.getElementById('simple-editor').setSelectionRange(6, 6)");

        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("\t- one\n\t- \n\t- three", await SimpleValueAsync());
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("\t- one\n\t\n\t- three", await SimpleValueAsync());

        // The cursor stays after the indent, and the next Enter is a plain line break
        await Page.Keyboard.TypeAsync("x");
        Assert.Equal("\t- one\n\tx\n\t- three", await SimpleValueAsync());
    }

    [Fact]
    public async Task Shift_Enter_and_text_that_is_no_list_get_a_plain_line_break()
    {
        await OpenSimpleViewAsync("- item");
        await Page.Keyboard.PressAsync("Shift+Enter");
        Assert.Equal("- item\n", await SimpleValueAsync());

        await OpenSimpleViewAsync("-not a list");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("-not a list\n", await SimpleValueAsync());
    }

    [Fact]
    public async Task Only_markdown_files_go_on_with_lists()
    {
        await OpenSimpleViewAsync("- item", ".txt");

        await Page.Keyboard.PressAsync("Enter");

        Assert.Equal("- item\n", await SimpleValueAsync());
    }

    [Fact]
    public async Task The_code_editor_goes_on_with_a_list_too()
    {
        string path = NewPath();
        _ = Tree.File(path, "  - item");
        await OpenAsync("/" + path + "?edit");
        await WaitForEditorAsync();
        _ = await Page.EvaluateAsync("() => { window.editor.focus(); window.editor.setPosition({ lineNumber: 1, column: 9 }); }");

        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("next");
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.PressAsync("Enter");

        // Monaco's line breaks are those of the system
        Assert.Equal("  - item\n  - next\n  ", (await Page.EvaluateAsync<string>("() => window.editor.getValue()")).ReplaceLineEndings("\n"));
    }

    // The cursor in the middle of the text of the second line
    private async Task PutCursorInSecondLineAsync()
        => _ = await Page.EvaluateAsync("() => { const field = document.getElementById('simple-editor'); const at = field.value.indexOf('\\n') + 5; field.setSelectionRange(at, at); }");

    [Fact]
    public async Task Tab_on_a_list_item_indents_the_whole_item_and_shift_tab_takes_it_back()
    {
        await OpenSimpleViewAsync("- one\n- two");
        await PutCursorInSecondLineAsync();

        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal("- one\n    - two", await SimpleValueAsync());
        await Expect(Page.Locator("#simple-editor")).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Shift+Tab");
        Assert.Equal("- one\n- two", await SimpleValueAsync());
    }

    [Fact]
    public async Task The_indent_button_indents_a_list_item_as_a_whole_too()
    {
        await OpenSimpleViewAsync("- one\n- two");
        await PutCursorInSecondLineAsync();

        await Page.Locator("#indent-button").ClickAsync();

        Assert.Equal("- one\n    - two", await SimpleValueAsync());
    }

    [Fact]
    public async Task Tab_outside_a_list_moves_the_focus_on_in_the_simple_editor()
    {
        await OpenSimpleViewAsync("plain\ntext");
        await PutCursorInSecondLineAsync();

        await Page.Keyboard.PressAsync("Tab");

        Assert.Equal("plain\ntext", await SimpleValueAsync());
        await Expect(Page.Locator("#simple-editor")).Not.ToBeFocusedAsync();
    }

    [Fact]
    public async Task Tab_on_a_list_item_indents_it_in_the_code_editor()
    {
        string path = NewPath();
        _ = Tree.File(path, "- one\n- two");
        await OpenAsync("/" + path + "?edit");
        await WaitForEditorAsync();
        _ = await Page.EvaluateAsync("() => { window.editor.focus(); window.editor.setPosition({ lineNumber: 2, column: 4 }); }");

        await Page.Keyboard.PressAsync("Tab");

        Assert.Equal("- one\n    - two", (await Page.EvaluateAsync<string>("() => window.editor.getValue()")).ReplaceLineEndings("\n"));
    }
}
