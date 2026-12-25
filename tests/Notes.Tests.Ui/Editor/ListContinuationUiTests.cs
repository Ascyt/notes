using Microsoft.Playwright;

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
        await SimpleEditor.FocusAsync();
        await SelectInSimpleEditorAsync(contents.Length, contents.Length);
    }

    [Theory]
    [InlineData("  - item", "  - item\n  - next")]
    [InlineData("* item", "* item\n* next")]
    [InlineData("9. item", "9. item\n10. next")]
    [InlineData("1) item", "1) item\n2) next")]
    [InlineData(". item", ". item\n. next")]
    [InlineData(". [x] done", ". [x] done\n. [ ] next")]
    [InlineData(".gitignore", ".gitignore\nnext")]
    [InlineData("- [x] done", "- [x] done\n- [ ] next")]
    public async Task Enter_in_a_list_starts_the_next_item(string line, string expected)
    {
        await OpenSimpleViewAsync(line);

        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("next");

        Assert.Equal(expected, await SimpleTextAsync());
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

        Assert.Equal(expected, await SimpleTextAsync());
    }

    [Fact]
    public async Task A_second_enter_takes_away_the_bullet_the_first_one_made_also_between_other_items()
    {
        await OpenSimpleViewAsync("\t- one\n\t- three");
        await SelectInSimpleEditorAsync(6, 6);

        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("\t- one\n\t- \n\t- three", await SimpleTextAsync());
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("\t- one\n\t\n\t- three", await SimpleTextAsync());

        // The cursor stays after the indent, and the next Enter is a plain line break
        await Page.Keyboard.TypeAsync("x");
        Assert.Equal("\t- one\n\tx\n\t- three", await SimpleTextAsync());
    }

    [Fact]
    public async Task Shift_Enter_and_text_that_is_no_list_get_a_plain_line_break()
    {
        await OpenSimpleViewAsync("- item");
        await Page.Keyboard.PressAsync("Shift+Enter");
        Assert.Equal("- item\n", await SimpleTextAsync());

        await OpenSimpleViewAsync("-not a list");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("-not a list\n", await SimpleTextAsync());
    }

    [Fact]
    public async Task Enter_of_a_phone_that_does_not_tell_the_key_goes_on_with_the_list_too()
    {
        await using IBrowserContext phone = await Fixture.Browser!.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Fixture.BaseUrl,
            ExtraHTTPHeaders = new Dictionary<string, string> { [TestUser.HeaderName] = User.ToHeader()! },
            UserAgent = "Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Mobile Safari/537.36",
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
            HasTouch = true,
            IsMobile = true
        });
        string path = NewPath();
        _ = Tree.File(path, "- item");
        IPage page = await phone.NewPageAsync();
        _ = await page.GotoAsync($"/{path}?edit&editor=simple");
        await page.EvaluateAsync("() => { simpleEditor.focus(); simpleEditor.select(6, 6); }");

        await page.EvaluateAsync("""
            () => void simpleEditor.view.contentDOM.dispatchEvent(
                new InputEvent('beforeinput', { inputType: 'insertParagraph', bubbles: true, cancelable: true }))
            """);

        _ = await page.WaitForFunctionAsync("() => simpleEditor.getText() === '- item\\n- '");
    }

    [Fact]
    public async Task Only_markdown_files_go_on_with_lists()
    {
        await OpenSimpleViewAsync("- item", ".txt");

        await Page.Keyboard.PressAsync("Enter");

        Assert.Equal("- item\n", await SimpleTextAsync());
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
        => await Page.EvaluateAsync("() => { const at = simpleEditor.getText().indexOf('\\n') + 5; simpleEditor.select(at, at); }");

    [Fact]
    public async Task Tab_on_a_list_item_indents_the_whole_item_and_shift_tab_takes_it_back()
    {
        await OpenSimpleViewAsync("- one\n- two");
        await PutCursorInSecondLineAsync();

        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal("- one\n    - two", await SimpleTextAsync());
        await Expect(SimpleEditor).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Shift+Tab");
        Assert.Equal("- one\n- two", await SimpleTextAsync());
    }

    [Fact]
    public async Task The_indent_button_indents_a_list_item_as_a_whole_too()
    {
        await OpenSimpleViewAsync("- one\n- two");
        await PutCursorInSecondLineAsync();

        await Page.Locator("#indent-button").ClickAsync();

        Assert.Equal("- one\n    - two", await SimpleTextAsync());
    }

    [Fact]
    public async Task Tab_outside_a_list_moves_the_focus_on_in_the_simple_editor()
    {
        await OpenSimpleViewAsync("plain\ntext");
        await PutCursorInSecondLineAsync();

        await Page.Keyboard.PressAsync("Tab");

        Assert.Equal("plain\ntext", await SimpleTextAsync());
        await Expect(SimpleEditor).Not.ToBeFocusedAsync();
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

    /// <summary>In the texts, "|" is the cursor.</summary>
    public static TheoryData<string, string> ItemsPutIn => new()
    {
        { "1. a|\n2. b\n3. c\n\ntext", "1. a\n2. |\n3. b\n4. c\n\ntext" },
        { "1. a|b\n2. c", "1. a\n2. |b\n3. c" },
        // Across a blank line, past what is in the items, and only those of the same level
        { "1. a|\n    1. x\n\n2. b", "1. a\n2. |\n    1. x\n\n3. b" },
        { "- p\n    1. a|\n    2. b\n- q\n    3. c", "- p\n    1. a\n    2. |\n    3. b\n- q\n    3. c" },
        // What is in an item whose number gets longer stays in it
        { "8. a|\n9. b\n   - x\n10. c", "8. a\n9. |\n10. b\n    - x\n11. c" },
        // Lists that don't count up one by one, and other lists
        { "1. a|\n1. b\n1. c", "1. a\n2. |\n1. b\n1. c" },
        { "1. a|\n2. b\n7. c", "1. a\n2. |\n3. b\n7. c" },
        { "1. a|\n\ntext\n\n2. b", "1. a\n2. |\n\ntext\n\n2. b" },
        { "1. a|\n2) b", "1. a\n2. |\n2) b" },
        { "1. a|\n# h\n2. b", "1. a\n2. |\n# h\n2. b" },
        { ". a|\n. b", ". a\n. |\n. b" }
    };

    [Theory]
    [MemberData(nameof(ItemsPutIn))]
    public async Task An_item_put_in_makes_the_numbers_below_count_on_in_one_step(string before, string after)
    {
        foreach (string editor in new[] { "simple", "code" })
        {
            string path = NewPath();
            _ = Tree.File(path, before.Replace("|", ""));
            await OpenAsync($"/{path}?edit&editor={editor}");
            if (editor == "code")
                await WaitForEditorAsync();
            _ = await Page.EvaluateAsync("at => { shownEditor.apply({ edits: [], selection: { start: at, end: at } }); shownEditor.focus(); }",
                before.IndexOf('|'));

            await Page.Keyboard.PressAsync("Enter");
            Assert.Equal(after, await Page.EvaluateAsync<string>(
                "() => { const { text, selection } = shownEditor.read(); return text.slice(0, selection.start) + '|' + text.slice(selection.start); }"));

            await Page.Keyboard.PressAsync("Control+z");
            Assert.Equal(before.Replace("|", ""), await Page.EvaluateAsync<string>("() => shownEditor.read().text"));
        }
    }

    [Fact]
    public async Task An_item_without_a_number_has_the_color_of_one_with_a_number_also_further_in()
    {
        string path = NewPath();
        _ = Tree.File(path, "1. a\n    1. b\n\n. a\n    . b");
        await OpenAsync($"/{path}?edit&editor=code");
        await WaitForEditorAsync();

        // (The colors come a moment after the text)
        _ = await Page.WaitForFunctionAsync("""
            () => {
                const colorOf = start => {
                    const span = [...document.querySelectorAll('#editor .view-line span span')]
                        .find(part => part.textContent.replaceAll('\u00a0', ' ').startsWith(start));
                    return span && getComputedStyle(span).color;
                };
                return colorOf('1. ') && colorOf('1. ') === colorOf('. ') && colorOf('    1. ') === colorOf('    . ')
                    && colorOf('1. ') !== colorOf('a');
            }
            """);
    }
}
