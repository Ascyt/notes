using Microsoft.Playwright;

namespace Notes.Tests.Ui.Markdown;

/// <summary>The preview of a markdown file follows what is written in another tab (LivePreviews, markdown-live.ts).</summary>
public sealed class LivePreviewUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    /// <summary>Opens the file in the editor of another tab and types at a place of it.</summary>
    private async Task TypeInAnotherTabAsync(string path, int line, int column, string text)
    {
        IPage editing = await Context.NewPageAsync();
        _ = await editing.GotoAsync(path + "?edit");
        _ = await editing.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        _ = await editing.EvaluateAsync($"() => {{ window.editor.focus(); window.editor.setPosition({{ lineNumber: {line}, column: {column} }}); }}");
        await editing.Keyboard.TypeAsync(text);
    }

    private ILocator Paragraph(string text) => Page.Locator("#markdown-preview p", new PageLocatorOptions { HasTextString = text });

    /// <summary>Until the preview shows it: what is typed in a row is sent at most every little while, by the app's clock.</summary>
    private async Task WaitUntilShownAsync(ILocator locator)
    {
        await MoveClockUntilAsync(async () => await locator.CountAsync() > 0);
        await Expect(locator.First).ToBeVisibleAsync();
    }

    [Fact]
    public async Task What_is_typed_elsewhere_shows_up_and_the_blocks_after_it_keep_their_place_in_the_text()
    {
        _ = Tree.File("docs/live.md", "First\n\nSecond");
        await OpenAsync("/docs/live.md");
        await Expect(Paragraph("Second")).ToHaveAttributeAsync("data-source-line", "3");
        ILocator kept = Paragraph("Second");
        _ = await kept.EvaluateAsync("p => p.dataset.kept = 'yes'");

        await TypeInAnotherTabAsync("/docs/live.md", 1, 1, "Zero\n\n");

        await WaitUntilShownAsync(Paragraph("Zero"));
        // (The line breaks typed after it may only come with the next change, so the clock has to go on until they are there)
        await MoveClockUntilAsync(async () => await kept.GetAttributeAsync("data-source-line") == "5");
        // Only what changed was replaced: the paragraph after it is the same element, two lines further down
        await Expect(kept).ToHaveAttributeAsync("data-kept", "yes");
        await Expect(kept).ToHaveAttributeAsync("data-source-line", "5");
    }

    [Fact]
    public async Task Math_that_is_added_is_rendered_although_the_page_had_none()
    {
        _ = Tree.File("docs/math.md", "No math yet");
        await OpenAsync("/docs/math.md");

        await TypeInAnotherTabAsync("/docs/math.md", 1, 12, "\n\n$x^2$");

        ILocator formula = Page.Locator("#markdown-preview .katex");
        await MoveClockUntilAsync(async () => await formula.CountAsync() > 0);
        await Expect(formula.First).ToBeVisibleAsync();
    }
}
