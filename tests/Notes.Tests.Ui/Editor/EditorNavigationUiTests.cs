using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>
/// Getting around in a file: Ctrl+G with lines counted from the cursor (editor-go-to-line.ts), back and forward through the places of the
/// cursor (editor-cursor-history.ts), and the views sharing where the file was scrolled to (file-scroll-memory.ts, source-scrollers.ts).
/// </summary>
public sealed class EditorNavigationUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(i => "line " + i));

    private async Task OpenInCodeEditorAsync(int cursorLine)
    {
        _ = Tree.File("docs/long.md", Lines(200));
        await OpenAsync("/docs/long.md?edit");
        await WaitForEditorAsync();
        _ = await Page.EvaluateAsync($"() => {{ window.editor.focus(); window.editor.setPosition({{ lineNumber: {cursorLine}, column: 1 }}); }}");
    }

    private async Task<int> CursorLineAsync()
        => await Page.EvaluateAsync<int>("() => window.editor.getPosition().lineNumber");

    [Fact]
    public async Task Ctrl_G_goes_to_a_line_or_a_number_of_lines_up_or_down()
    {
        await OpenInCodeEditorAsync(50);

        await Page.Keyboard.PressAsync("Control+g");
        await Page.Keyboard.TypeAsync("+20");
        // Counted from the cursor while it is typed
        await Expect(Page.Locator(".monaco-editor .line-numbers", new PageLocatorOptions { HasTextString = "+20" })).ToHaveCountAsync(1);
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal(70, await CursorLineAsync());
        await Expect(Page.Locator(".editor-go-to-line")).ToHaveCountAsync(0);

        await Page.Keyboard.PressAsync("Control+g");
        await Page.Keyboard.TypeAsync("-30");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal(40, await CursorLineAsync());

        await Page.Keyboard.PressAsync("Control+g");
        await Page.Keyboard.TypeAsync("150:3");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal(150, await CursorLineAsync());
    }

    [Fact]
    public async Task Escape_in_the_field_of_Ctrl_G_goes_back_to_where_the_cursor_was()
    {
        await OpenInCodeEditorAsync(50);

        await Page.Keyboard.PressAsync("Control+g");
        await Page.Keyboard.TypeAsync("180");
        await Page.Keyboard.PressAsync("Escape");

        Assert.Equal(50, await CursorLineAsync());
        await Expect(Page.Locator(".editor-go-to-line")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Alt_left_and_right_go_back_and_forward_through_the_places_the_cursor_jumped_from()
    {
        await OpenInCodeEditorAsync(10);
        _ = await Page.EvaluateAsync("() => window.editor.setPosition({ lineNumber: 100, column: 1 })");
        // A small step only moves the place along
        _ = await Page.EvaluateAsync("() => window.editor.setPosition({ lineNumber: 102, column: 1 })");
        _ = await Page.EvaluateAsync("() => window.editor.setPosition({ lineNumber: 180, column: 1 })");

        await Page.Keyboard.PressAsync("Alt+ArrowLeft");
        Assert.Equal(102, await CursorLineAsync());
        await Page.Keyboard.PressAsync("Alt+ArrowLeft");
        Assert.Equal(10, await CursorLineAsync());
        await Page.Keyboard.PressAsync("Alt+ArrowRight");
        Assert.Equal(102, await CursorLineAsync());
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/docs/long.md\\?edit$"));
    }

    [Fact]
    public async Task The_rendered_view_opens_where_it_was_left_but_a_reload_starts_at_the_top()
    {
        _ = Tree.File("docs/long.md", string.Join("\n\n", Enumerable.Range(1, 200).Select(i => "Paragraph " + i)));
        await OpenAsync("/docs/long.md");
        _ = await Page.EvaluateAsync("() => window.scrollTo({ top: 1200, behavior: 'instant' })");
        // (Kept a moment after the last scroll, and when the page is left)
        await OpenAsync("/docs");
        await OpenAsync("/docs/long.md");

        // (Kept as a line of the text, which is found again to the pixel or so)
        Assert.InRange(await Page.EvaluateAsync<double>("() => window.scrollY"), 1198, 1202);

        _ = await Page.ReloadAsync();
        Assert.Equal(0, await Page.EvaluateAsync<double>("() => window.scrollY"));
    }

    // A markdown file of paragraphs, "Paragraph 1" at line 1, "Paragraph 2" at line 3 and so on
    private const int Paragraphs = 120;
    private static int LineOfParagraph(int paragraph) => 2 * paragraph - 1;

    private void LongMarkdown()
        => _ = Tree.File("docs/paragraphs.md", string.Join("\n\n", Enumerable.Range(1, Paragraphs).Select(i => "Paragraph " + i)));

    /// <summary>The number of the paragraph at the top of the preview, under the navbar, the breadcrumb and the toolbar.</summary>
    private async Task<int> PreviewTopParagraphAsync()
        => await Page.EvaluateAsync<int>("""
            () => {
                const covered = [...document.querySelectorAll('#site-header, .sticky-breadcrumb, .toolbar')].reduce((sum, part) => sum + part.getBoundingClientRect().height, 0);
                const shown = [...document.querySelectorAll('#markdown-preview p')].find(p => p.getBoundingClientRect().bottom > covered + 1);
                return parseInt(shown.textContent.replace('Paragraph ', ''), 10);
            }
            """);

    [Fact]
    public async Task The_preview_opens_at_the_part_of_the_text_the_editor_was_scrolled_to()
    {
        LongMarkdown();
        await OpenAsync("/docs/paragraphs.md?edit");
        await WaitForEditorAsync();
        _ = await Page.EvaluateAsync($"() => window.editor.setScrollTop(window.editor.getTopForLineNumber({LineOfParagraph(60)}))");

        await Page.Locator("#preview-button").ClickAsync();
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();

        // (It is visible a moment before it is scrolled)
        for (int attempt = 0; attempt < 50 && await PreviewTopParagraphAsync() is (< 59 or > 61); attempt++)
            await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.InRange(await PreviewTopParagraphAsync(), 59, 61);
    }

    [Fact]
    public async Task The_editor_opens_at_the_part_of_the_text_the_preview_was_scrolled_to()
    {
        LongMarkdown();
        await OpenAsync("/docs/paragraphs.md");
        _ = await Page.EvaluateAsync("""
            () => {
                const covered = [...document.querySelectorAll('#site-header, .sticky-breadcrumb, .toolbar')].reduce((sum, part) => sum + part.getBoundingClientRect().height, 0);
                const paragraph = [...document.querySelectorAll('#markdown-preview p')][79];
                window.scrollTo({ top: paragraph.getBoundingClientRect().top + window.scrollY - covered, behavior: 'instant' });
            }
            """);

        // (By its key: clicking would scroll the page to the toolbar first)
        await Page.Keyboard.PressAsync("e");
        await WaitForEditorAsync();

        _ = await Page.WaitForFunctionAsync("line => Math.abs(window.editor.getVisibleRanges()[0].startLineNumber - line) <= 2", LineOfParagraph(80));
    }

    [Fact]
    public async Task The_simple_view_starts_at_the_part_of_the_text_the_code_editor_was_scrolled_to()
    {
        LongMarkdown();
        await OpenAsync("/docs/paragraphs.md?edit");
        await WaitForEditorAsync();
        _ = await Page.EvaluateAsync($"() => window.editor.setScrollTop(window.editor.getTopForLineNumber({LineOfParagraph(70)}))");

        _ = await Page.EvaluateAsync("() => toggleSimpleView()");

        // The line at the top of the field, as it wraps the text
        double simpleTopLine = await Page.EvaluateAsync<double>("""
            () => {
                const field = document.getElementById('simple-editor');
                const lineHeight = parseFloat(getComputedStyle(field).lineHeight);
                const paddingTop = parseFloat(getComputedStyle(field).paddingTop);
                return Math.floor((field.scrollTop - paddingTop) / lineHeight) + 1;
            }
            """);
        Assert.InRange(simpleTopLine, LineOfParagraph(70) - 2, LineOfParagraph(70) + 2);
    }
}
