namespace Notes.Tests.Ui.Editor;

/// <summary>What folds in a Markdown file (markdown-folding.ts), and the keys for it (editor-folding.ts).</summary>
public sealed class EditorFoldingUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private async Task OpenEditorAsync(string contents, string query = "?edit&editor=code")
    {
        string path = "docs/folding-" + Guid.NewGuid().ToString("N") + ".md";
        _ = Tree.File(path, contents);
        await OpenAsync($"/{path}{query}");
        await WaitForEditorAsync();
    }

    // How many lines are in sight
    private async Task ExpectLinesAsync(int count)
        => await Expect(Page.Locator("#editor .view-lines .view-line")).ToHaveCountAsync(count);

    [Fact]
    public async Task Sections_lines_blocks_boxes_and_items_fold()
    {
        await OpenEditorAsync("text");
        (string Text, string Ranges)[] cases =
        [
            // Sections, up to the next heading of the same or a higher level, without the blank lines at their end
            ("# a\nb\n## c\nd\n\n# e\nf", "1-4 3-4 6-7"),
            ("## a\nb\n# c\nd", "1-2 3-4"),
            ("a\n=\nb\n\nc\nd\n---\ne", "1-8 5-8"),
            ("#no heading\ntext", ""),
            // Lines, up to the next one or a heading
            ("# a\nb\n\n---\nc\n\n***\nd\n## e\nf", "1-10 4-5 7-8 9-10"),
            ("- a\n---\nb", "2-3"),
            // Code: what looks like something else in it is only text
            ("```\n# a\n---\n- b\n  c\n```\nd", "1-6"),
            ("# a\n```\n# b\n```\nc", "1-5 2-4"),
            ("$$\nx\n$$", "1-3"),
            // Boxes, also in each other, whose sections end with them
            ("::: note\na\n:::\nb", "1-3"),
            (":::: a\n::: b\nc\n:::\nd\n::::\ne", "1-6 2-4"),
            ("# a\n\n::: b\n# c\nd\n:::\n\ne", "1-8 3-6 4-5"),
            // Longer fields, unless they are never closed, or another field is between
            ("a::\n# b\nc\n::\nd", "1-4 2-3"),
            ("# a\nb:: 1\nc::\nd\n\n::\ne", "1-7 3-6"),
            ("a::\nb\nc:: 1\n::", ""),
            ("a::\nb", ""),
            ("a::\n```\n::\nb:: 1\n```\n::", "1-6 2-5"),
            ("::: x\na::\nb\n::\n:::", "1-5"),
            // Items, with what is further in
            ("- a\n  - b\n    c\n- d\n\n  e\n\nf", "1-3 2-3 4-6"),
            (". a\n\t. b\n1. c", "1-2"),
            ("- a\n  ```\nx\n  ```\n- b", "1-4 2-4"),
            ("> # a\n> b", "")
        ];
        List<string> wrong = [];
        foreach ((string text, string ranges) in cases)
        {
            string found = await Page.EvaluateAsync<string>("text => markdownFolding.rangesOf(text).map(({ start, end }) => start + '-' + end).join(' ')", text);
            if (found != ranges)
                wrong.Add($"{text.Replace("\n", "⏎")}: {found} instead of {ranges}");
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public async Task The_keys_fold_what_the_cursor_is_in_and_everything()
    {
        await OpenEditorAsync("# a\nb\n\n## c\nd\n\n# e\nf");
        await ExpectLinesAsync(8);
        _ = await Page.EvaluateAsync("() => { editor.setPosition({ lineNumber: 5, column: 1 }); editor.focus(); }");

        // (Retried, as Monaco looks for what folds a moment after the text is there)
        await Page.WaitForFunctionAsync("async () => (await editor.getContribution('editor.contrib.folding').getFoldingModel()).regions.length === 3");
        await Page.Keyboard.PressAsync("Alt+,");
        await ExpectLinesAsync(7);
        await Page.Keyboard.PressAsync("Alt+,");
        await ExpectLinesAsync(8);

        await Page.Keyboard.PressAsync("Alt+.");
        await ExpectLinesAsync(3); // (the blank line before the second section stays)
        await Page.Locator("#fold-all-button").ClickAsync();
        await ExpectLinesAsync(8);

        // Going into folded text unfolds it
        await Page.Keyboard.PressAsync("Alt+.");
        await ExpectLinesAsync(3);
        _ = await Page.EvaluateAsync("() => editor.setPosition({ lineNumber: 5, column: 1 })");
        await Expect(Page.Locator("#editor .view-lines")).ToContainTextAsync("d");
    }

    [Fact]
    public async Task The_button_is_only_there_in_the_code_editor()
    {
        await OpenEditorAsync("# a\nb", "?edit"); // (which editor it is can't be changed where the address says it)
        await Expect(Page.Locator("#fold-all-button")).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Alt+Shift+E");

        await Expect(Page.Locator("#fold-all-button")).ToBeHiddenAsync();
    }
}
