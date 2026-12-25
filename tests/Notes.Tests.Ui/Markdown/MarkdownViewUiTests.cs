using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Markdown;

/// <summary>A rendered Markdown file: what is drawn by scripts (math, diagrams), saving it as a PDF, and the ways between it and the editor.</summary>
public sealed class MarkdownViewUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task Html_in_a_note_is_text_in_the_preview_and_never_runs()
    {
        _ = Tree.File("docs/evil.md", "<script>window.pwned = 1</script>\n\n<img src=x onerror=\"window.pwned = 2\">\n\n[go](javascript:window.pwned=3)");

        await OpenAsync("/docs/evil.md");
        await Expect(Page.Locator("#markdown-preview")).ToContainTextAsync("<script>window.pwned = 1</script>");
        await Page.Locator("#markdown-preview").GetByText("go").ClickAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.True(await Page.EvaluateAsync<bool>("() => window.pwned === undefined"));
    }

    [Fact]
    public async Task Math_and_diagrams_are_rendered()
    {
        _ = Tree.File("docs/math.md", "Inline $a^2$.\n\n$$\n\\frac{1}{2}\n$$\n\n```mermaid\ngraph TD; A-->B\n```");

        await OpenAsync("/docs/math.md");

        await Expect(Page.Locator("#markdown-preview span.math .katex")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#markdown-preview div.math .katex-display")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#markdown-preview .markdown-diagram svg")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Saving_as_pdf_prints_in_the_light_theme_with_the_file_name_as_title_and_puts_both_back()
    {
        _ = Tree.File("docs/diagram.md", "```mermaid\ngraph TD; A-->B\n```");
        await OpenAsync("/docs/diagram.md");
        await Expect(Page.Locator("#markdown-preview .markdown-diagram svg")).ToHaveCountAsync(1);
        _ = await Page.EvaluateAsync("() => chooseTheme('dark')");
        string title = await Page.TitleAsync();

        // The print dialog can't be used from a test: what the page is like when it would open is noted instead
        _ = await Page.EvaluateAsync("""
            () => window.print = () => window.printed = {
                theme: getTheme(),
                title: document.title
            }
            """);
        await Page.Keyboard.PressAsync("Control+p");
        _ = await Page.WaitForFunctionAsync("() => window.printed !== undefined");
        Assert.Equal("light", await Page.EvaluateAsync<string>("() => window.printed.theme"));
        Assert.Equal("diagram", await Page.EvaluateAsync<string>("() => window.printed.title"));

        _ = await Page.EvaluateAsync("() => window.dispatchEvent(new Event('afterprint'))");
        Assert.Equal("dark", await Page.EvaluateAsync<string>("() => getTheme()"));
        Assert.Equal(title, await Page.TitleAsync());
        Assert.Equal("dark", await Page.EvaluateAsync<string>("() => pageOptions.value('theme')"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saving_as_pdf_tells_to_turn_off_the_browsers_header_and_footer_only_where_they_can_not_be_replaced(bool canReplace)
    {
        // Firefox, for instance, has no page margin boxes
        if (!canReplace)
            await Page.AddInitScriptAsync("delete window.CSSMarginRule");
        // Paused, so the frames are held back and what happens before the dialog opens can be looked at (installed alone, the time runs on)
        await Page.Clock.InstallAsync();
        await Page.Clock.PauseAtAsync(DateTime.Now.AddMinutes(1));
        await OpenAsync("/docs/a.md");
        // The print dialog blocks the page, so the hint must already be there when it opens
        _ = await Page.EvaluateAsync("() => window.print = () => window.hintsWhenPrinted = document.querySelectorAll(\".toast-card[data-kind='info']\").length");

        await Page.Locator("#pdf-button").ClickAsync();
        if (!canReplace)
        {
            await Expect(Page.Locator(".toast-card[data-kind='info']")).ToBeVisibleAsync();
            Assert.True(await Page.EvaluateAsync<bool>("() => window.hintsWhenPrinted === undefined"), "the dialog waits until the hint is drawn");
        }
        await Page.Clock.RunForAsync(100);
        _ = await Page.WaitForFunctionAsync("() => window.hintsWhenPrinted !== undefined");

        Assert.Equal(canReplace ? 0 : 1, await Page.EvaluateAsync<int>("() => window.hintsWhenPrinted"));
    }

    [Fact]
    public async Task Tapping_an_abbreviation_shows_what_it_stands_for_and_tapping_elsewhere_hides_it()
    {
        _ = Tree.File("docs/abbreviations.md", "The W3C makes standards.\n\n*[W3C]: World Wide Web Consortium");
        await Page.SetViewportSizeAsync(390, 844);

        await OpenAsync("/docs/abbreviations.md");
        await Page.Locator("#markdown-preview abbr").ClickAsync();
        await Expect(Page.Locator(".tooltip")).ToContainTextAsync("World Wide Web Consortium");

        await Page.Mouse.ClickAsync(5, 400);
        await Expect(Page.Locator(".tooltip")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task A_diagram_that_can_not_be_drawn_shows_its_text_and_why()
    {
        _ = Tree.File("docs/broken.md", "```mermaid\nthis is no diagram\n```");

        await OpenAsync("/docs/broken.md");

        await Expect(Page.Locator("#markdown-preview [data-diagram-error]")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#markdown-preview code.language-mermaid")).ToContainTextAsync("this is no diagram");
    }

    [Fact]
    public async Task A_diagram_can_not_run_scripts()
    {
        _ = Tree.File("docs/evil-diagram.md", "```mermaid\ngraph TD; A[\"<img src=x onerror='window.pwned = 1'>\"]-->B\nclick A call alert()\n```");

        await OpenAsync("/docs/evil-diagram.md");
        await Expect(Page.Locator("#markdown-preview .markdown-diagram")).ToHaveCountAsync(1);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.True(await Page.EvaluateAsync<bool>("() => window.pwned === undefined"));
        // While mermaid draws it, the label is markup for a moment, whose handler the site's policy stops on top of that
        AllowBlockingByPolicy();
    }

    [Fact]
    public async Task The_scripts_for_math_and_diagrams_are_only_loaded_where_they_are_used()
    {
        _ = Tree.File("docs/plain.md", "No math, only 5 dollars and `code`.");

        await OpenAsync("/docs/plain.md");
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();

        Assert.True(await Page.EvaluateAsync<bool>("() => window.katex === undefined && window.mermaid === undefined"));
    }

    [Fact]
    public async Task Links_to_other_sites_open_in_a_new_tab_and_links_to_the_notes_do_not()
    {
        _ = Tree.File("docs/links.md", "[out](https://example.com) [in](/docs/a.md)");

        await OpenAsync("/docs/links.md");

        await Expect(Page.Locator("#markdown-preview a[href='https://example.com']")).ToHaveAttributeAsync("target", "_blank");
        await Expect(Page.Locator("#markdown-preview a[href='/docs/a.md']")).Not.ToHaveAttributeAsync("target", new Regex(".*"));
    }

    [Fact]
    public async Task Markdown_opens_rendered_and_e_goes_back_and_forth_between_it_and_the_editor()
    {
        await OpenAsync("/docs/a.md");
        await Expect(Page.Locator("#markdown-preview")).ToContainTextAsync("a");
        await Expect(Page.Locator("#editor")).ToHaveCountAsync(0);

        await Page.Keyboard.PressAsync("e");
        await Expect(Page).ToHaveURLAsync(new Regex("/docs/a\\.md\\?edit$"));
        await WaitForEditorAsync();
        Assert.Equal("a", await Page.EvaluateAsync<string>("() => window.editor.getValue()"));

        // While the editor has the focus the key is typed. Escape leaves it.
        await Page.Keyboard.PressAsync("e");
        Assert.Equal("ea", await Page.EvaluateAsync<string>("() => window.editor.getValue()"));
        await Page.Keyboard.PressAsync("Escape");
        await Page.Keyboard.PressAsync("e");
        await Expect(Page).ToHaveURLAsync(new Regex("/docs/a\\.md\\?$"));
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task The_buttons_of_the_toolbar_go_between_preview_and_editor()
    {
        await OpenAsync("/docs/a.md");
        await Expect(Page.Locator("#save-button")).ToHaveCountAsync(0);
        await Page.Locator("#edit-button").ClickAsync();
        await WaitForEditorAsync();
        await Expect(Page.Locator("#save-button")).ToHaveCountAsync(1);

        await Page.Locator("#preview-button").ClickAsync();
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Markdown_that_can_not_be_changed_leads_to_its_source_read_only()
    {
        await OpenAsync("/mixed/view.md");
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();
        await Expect(Page.Locator("#edit-button")).ToHaveCountAsync(0);

        await Page.Keyboard.PressAsync("e");
        await Expect(Page).ToHaveURLAsync(new Regex("/mixed/view\\.md\\?edit$"));
        await WaitForEditorAsync();
        Assert.True(await Page.EvaluateAsync<bool>("() => window.editor.getOption(monaco.editor.EditorOption.readOnly)"));

        await Page.Locator("#preview-button").ClickAsync();
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Other_text_files_only_have_the_editor()
    {
        _ = Tree.File("docs/plain.txt", "text");

        await OpenAsync("/docs/plain.txt");
        await WaitForEditorAsync();

        await Expect(Page.Locator("#edit-button")).ToHaveCountAsync(0);
        await Expect(Page.Locator("#preview-button")).ToHaveCountAsync(0);
        await Expect(Page.Locator("#markdown-preview")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task The_color_of_a_keyword_is_made_readable_for_the_theme()
    {
        Tree.File("docs/john.md", "# John");
        Tree.File("docs/page.md", "Ask @john or @john:link about it.");
        Tree.Keywords("docs", Cfg.Keywords("", ("john.md", "{ \"name\": \"@john\", \"previewColor\": \"#00008b\" }")));
        await OpenAsync("/docs/page.md");
        ILocator card = Page.Locator("a.reference"), link = Page.Locator("a.reference-colored:not(.reference)");

        await Page.EvaluateAsync("showTheme('light')");
        await Expect(card).ToHaveCSSAsync("color", "rgb(0, 0, 139)");
        await Expect(link).ToHaveCSSAsync("color", "rgb(0, 0, 139)");
        foreach (string dark in new[] { "dark", "midnight" })
        {
            await Page.EvaluateAsync("theme => showTheme(theme)", dark);
            // Lighter, and still blue
            await Expect(card).ToHaveCSSAsync("color", new System.Text.RegularExpressions.Regex("^rgb\\((1\\d\\d), \\1, 255\\)$"));
        }
    }
}
