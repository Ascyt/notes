namespace Notes.Tests.Ui.Editor;

/// <summary>
/// The boxes of the code editor (markdown-boxes.ts): what is left to fill in of written markup, which Tab goes through. In the texts, "|" is the
/// cursor.
/// </summary>
public sealed class MarkdownBoxesUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private async Task OpenEditorAsync(string marked)
    {
        // (A file of its own each time, as one that was edited live is kept for a while)
        string path = "docs/boxes-" + Guid.NewGuid().ToString("N") + ".md";
        _ = Tree.File(path, marked.Replace("|", ""));
        await OpenAsync($"/{path}?edit&editor=code");
        await WaitForEditorAsync();
        int cursor = marked.ReplaceLineEndings("\n").IndexOf('|');
        _ = await Page.EvaluateAsync("at => shownEditor.apply({ edits: [], selection: { start: at, end: at } })", cursor);
    }

    /// <summary>Presses the keys one after the other; what is in quotes is typed.</summary>
    private async Task PressAsync(params string[] keys)
    {
        foreach (string key in keys)
            if (key.StartsWith('"'))
                await Page.Keyboard.TypeAsync(key.Trim('"'));
            else
                await Page.Keyboard.PressAsync(key);
    }

    private async Task ExpectAsync(string marked, int boxes)
    {
        const string State = """
            () => {
                const { text, selection } = shownEditor.read();
                return text.slice(0, selection.start) + '|' + text.slice(selection.start, selection.end) + (selection.end > selection.start ? '|' : '')
                    + text.slice(selection.end);
            }
            """;
        Assert.Equal(marked, await Page.EvaluateAsync<string>(State));
        Assert.Equal(boxes, await Page.EvaluateAsync<int>(
            "() => window.editor.getModel().getAllDecorations().filter(decoration => decoration.options.className === 'markdown-box').length"));
        // Nothing stays that would catch the next Tab
        if (boxes == 0)
            Assert.False(await Page.EvaluateAsync<bool>("() => window.editor.getContribution('snippetController2').isInSnippet()"), "no snippet is left");
    }

    private async Task InsertAsync(string tool)
    {
        await Page.Keyboard.PressAsync("Alt+Shift+I");
        await Page.Locator($"[data-markdown-tool='{tool}']").ClickAsync();
    }

    [Fact]
    public async Task A_field_has_a_place_for_its_name_and_one_for_its_value()
    {
        await OpenEditorAsync("|");

        await InsertAsync("field");
        await PressAsync("\"city\"");
        await ExpectAsync("city|:: ", boxes: 1);
        await PressAsync("Tab", "\"Vienna\"");
        await ExpectAsync("city:: Vienna|", boxes: 1);
        await PressAsync("Tab");
        await ExpectAsync("city:: Vienna|", boxes: 0);

        await PressAsync("Enter");
        await InsertAsync("field");
        await PressAsync("\"a\"", "Tab", "\"b\"", "Enter");
        await ExpectAsync("city:: Vienna\na:: b\n|", boxes: 0);

        await InsertAsync("longer-field");
        await PressAsync("\"c\"", "Tab", "\"d\"", "Enter", "\"e\"", "Tab", "\"!\"");
        await ExpectAsync("city:: Vienna\na:: b\nc::\nd\ne\n::!|", boxes: 0);
    }

    [Fact]
    public async Task A_field_without_a_name_and_a_value_goes_again()
    {
        await OpenEditorAsync("|");
        await InsertAsync("field");
        await PressAsync("Tab", "Tab");
        await ExpectAsync("|", boxes: 0);
    }

    [Fact]
    public async Task Tab_leaves_a_box_and_the_one_around_it_after_it()
    {
        await OpenEditorAsync("|");

        await PressAsync("Control+i", "\"some \"", "Control+b", "\"very\"");
        await ExpectAsync("*some **very|***", boxes: 2);
        await PressAsync("Tab");
        await ExpectAsync("*some **very**|*", boxes: 1);
        await PressAsync("Tab");
        await ExpectAsync("*some **very***|", boxes: 0);
    }

    [Fact]
    public async Task What_is_typed_after_an_inner_box_is_still_in_the_outer_one()
    {
        await OpenEditorAsync("|");

        await PressAsync("Control+i", "\"a \"", "Control+b", "\"b\"", "Tab", "\" c\"", "Control+Shift+x", "\"d\"", "Tab", "Tab", "\" e\"");

        await ExpectAsync("*a **b** c~~d~~* e|", boxes: 0);
    }

    [Theory]
    [InlineData("Tab")]
    [InlineData("Escape")]
    [InlineData("ArrowLeft")]
    [InlineData("ArrowRight")]
    [InlineData("Control+Home")]
    public async Task An_empty_box_takes_its_marks_with_it(string key)
    {
        await OpenEditorAsync("one | two");
        await PressAsync("Control+b");
        await ExpectAsync("one **|** two", boxes: 1);

        await PressAsync(key);

        await ExpectAsync(key == "Control+Home" ? "|one  two" : "one | two", boxes: 0);
    }

    [Fact]
    public async Task Escape_and_leaving_with_the_cursor_close_all_boxes_and_keep_the_text()
    {
        await OpenEditorAsync("|");
        await PressAsync("Control+i", "\"a \"", "Control+b", "\"b\"", "Escape");
        await ExpectAsync("*a **b|***", boxes: 0);

        await OpenEditorAsync("|\n");
        await PressAsync("Control+i", "\"a \"", "Control+b", "\"b\"", "ArrowDown");
        await ExpectAsync("*a **b***\n|", boxes: 0);
    }

    [Fact]
    public async Task Switching_the_markup_off_or_undoing_it_ends_its_box()
    {
        await OpenEditorAsync("one | two");
        await PressAsync("Control+b", "Control+b");
        await ExpectAsync("one | two", boxes: 0);

        await PressAsync("Control+b", "Control+z");
        await ExpectAsync("one | two", boxes: 0);

        // Only the inner one, and Tab still leaves the other
        await PressAsync("Control+i", "\"a \"", "Control+b", "Control+b");
        await ExpectAsync("one *a |* two", boxes: 1);
        await PressAsync("Tab");
        await ExpectAsync("one *a *| two", boxes: 0);
    }

    [Fact]
    public async Task The_shortcut_at_the_end_of_the_text_leaves_its_box_too()
    {
        await OpenEditorAsync("|");

        await PressAsync("Control+i", "\"a \"", "Control+b", "\"b\"", "Control+b");
        await ExpectAsync("*a **b**|*", boxes: 1);
        await PressAsync("Tab");
        await ExpectAsync("*a **b***|", boxes: 0);
    }

    [Fact]
    public async Task In_a_list_tab_leaves_the_box_first_and_indents_after_it()
    {
        await OpenEditorAsync("- one\n- |");

        await PressAsync("Control+b", "\"two\"", "Tab");
        await ExpectAsync("- one\n- **two**|", boxes: 0);
        await PressAsync("Tab");
        await ExpectAsync("- one\n    - **two**|", boxes: 0);
    }

    [Fact]
    public async Task A_link_has_a_place_for_its_text_and_one_for_its_address()
    {
        await OpenEditorAsync("|");
        await PressAsync("Control+k", "\"text\"", "Tab");
        await ExpectAsync("[text](|)", boxes: 1);
        // (Not a path: Tab would take one that is suggested by then)
        await PressAsync("\"https://a.example\"", "Tab");
        await ExpectAsync("[text](https://a.example)|", boxes: 0);

        // The word is its text already, and stays if nothing is filled in
        await OpenEditorAsync("wo|rd");
        await PressAsync("Control+k");
        await ExpectAsync("[word](|)", boxes: 1);
        await PressAsync("Tab");
        await ExpectAsync("[word]()|", boxes: 0);
    }

    [Fact]
    public async Task Tab_goes_through_the_cells_of_a_table_also_with_line_breaks_of_windows()
    {
        await OpenEditorAsync("text\r\n\r\n|");
        _ = await Page.EvaluateAsync("() => document.querySelector('[data-markdown-tool=table]').click()");

        await PressAsync("\"a\"", "Tab", "\"b\"", "Tab", "\"c\"", "Tab", "\"d\"", "Tab");

        await ExpectAsync("text\n\n| a | b |\n|---|---|\n| c | d |\n|", boxes: 0);
    }

    [Fact]
    public async Task Someone_elses_changes_before_and_in_a_box_move_it_along()
    {
        await OpenEditorAsync("one\n|");
        await PressAsync("Control+b", "\"ab\"");

        _ = await Page.EvaluateAsync("""
            () => window.editor.getModel().applyEdits([
                { range: new monaco.Range(1, 1, 1, 1), text: 'zero\n' },
                { range: new monaco.Range(2, 4, 2, 4), text: 'X' }
            ])
            """);
        await ExpectAsync("zero\none\n**aXb|**", boxes: 1);
        await PressAsync("Tab");

        await ExpectAsync("zero\none\n**aXb**|", boxes: 0);
    }

    [Fact]
    public async Task Alt_up_moves_the_line_in_the_code_editor_and_leads_to_the_directory_elsewhere()
    {
        await OpenEditorAsync("one\ntw|o");
        await PressAsync("Alt+ArrowUp");
        await ExpectAsync("tw|o\none", boxes: 0);
        await PressAsync("Alt+ArrowDown");
        await ExpectAsync("one\ntw|o", boxes: 0);

        await PressAsync("Escape", "Alt+ArrowUp");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/docs$"));
    }
}
