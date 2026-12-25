using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>The colors of references in both editors (editor-references.ts).</summary>
public sealed class EditorReferencesUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Colored(string text) => Page.Locator("#editor .editor-reference", new PageLocatorOptions { HasTextString = text });
    private ILocator Red => Page.Locator("#editor .editor-reference-not-found");

    private async Task OpenEditorAsync(string text, string query = "?edit")
    {
        Tree.File("docs/john.md", "# John");
        Tree.File("docs/page.md", text);
        Tree.Keywords("docs", Cfg.Keywords("", ("john.md", "{ \"name\": \"@john\", \"editorColor\": \"#00008b\" }")));
        await OpenAsync("/docs/page.md" + query);
        await Expect(Page.Locator("#editor .view-lines")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task References_have_their_colors_from_the_start_in_each_theme()
    {
        await OpenEditorAsync("first line\r\nAsk @john, ./john.md\r\n\r\nor ./missing.md.");

        await Page.EvaluateAsync("showTheme('light')");
        await Expect(Colored("@john")).ToHaveCSSAsync("color", "rgb(0, 0, 139)");
        await Expect(Colored("./john.md")).ToHaveCSSAsync("color", "rgb(25, 135, 84)");
        await Expect(Red).ToHaveTextAsync("./missing.md");
        await Expect(Red).ToHaveCSSAsync("color", "rgb(220, 53, 69)");
        foreach (string dark in new[] { "dark", "midnight" })
        {
            await Page.EvaluateAsync("theme => showTheme(theme)", dark);
            await Expect(Colored("@john")).ToHaveCSSAsync("color", new System.Text.RegularExpressions.Regex("^rgb\\((1\\d\\d), \\1, 255\\)$"));
        }
    }

    [Fact]
    public async Task They_follow_what_is_typed()
    {
        await OpenEditorAsync("");
        await Page.Locator("#editor").ClickAsync();
        await Page.Keyboard.TypeAsync("Ask @john or ./missing.md now");

        await Expect(Colored("@john")).ToHaveTextAsync("@john");
        await Expect(Red).ToHaveTextAsync("./missing.md");

        // A letter right after it makes it another word
        await Page.EvaluateAsync("editor.setPosition({ lineNumber: 1, column: 10 })");
        await Page.Keyboard.TypeAsync("ny");
        await Expect(Colored("@john")).ToHaveCountAsync(0);
        await Expect(Red).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task What_was_changed_in_the_simple_editor_is_colored_in_the_code_editor()
    {
        await OpenEditorAsync("Ask @john");
        await Expect(Colored("@john")).ToHaveCountAsync(1);

        await Page.EvaluateAsync("toggleSimpleView()");
        await SimpleEditor.FillAsync("Ask\n\n./john.md or @john");
        await Page.EvaluateAsync("toggleSimpleView()");

        await Expect(Colored("./john.md")).ToHaveTextAsync("./john.md");
        await Expect(Colored("@john")).ToHaveTextAsync("@john");
    }

    [Fact]
    public async Task The_simple_editor_has_the_same_colors_which_follow_what_is_typed()
    {
        Tree.File("docs/john.md", "# John");
        Tree.File("docs/simple.md", "first line\r\nAsk @john, ./missing.md");
        Tree.Keywords("docs", Cfg.Keywords("", ("john.md", "{ \"name\": \"@john\", \"editorColor\": \"#00008b\" }")));
        await OpenAsync("/docs/simple.md?edit&editor=simple");
        ILocator colored = Page.Locator("#simple-editor .editor-reference");
        ILocator john = colored.Filter(new LocatorFilterOptions { HasTextString = "@john" });

        await Page.EvaluateAsync("showTheme('light')");
        await Expect(john).ToHaveTextAsync("@john");
        await Expect(john).ToHaveCSSAsync("color", "rgb(0, 0, 139)");
        await Expect(Page.Locator("#simple-editor .editor-reference-not-found")).ToHaveTextAsync("./missing.md");

        await SimpleEditor.FocusAsync();
        await Page.Keyboard.PressAsync("Control+End");
        await Page.Keyboard.TypeAsync(" or ./john.md now");
        await Expect(colored).ToHaveCountAsync(2);
        await Expect(colored.Last).ToHaveTextAsync("./john.md");
        await Expect(colored.Last).ToHaveCSSAsync("color", "rgb(25, 135, 84)");
    }
}
