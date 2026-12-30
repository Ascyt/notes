using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>The suggestions while a reference is typed in the code editor (reference-suggestions.ts).</summary>
public sealed class ReferenceSuggestionsUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Suggested => Page.Locator("#editor .suggest-widget.visible .monaco-list-row");
    private ILocator Selected => Page.Locator("#editor .suggest-widget.visible .monaco-list-row.focused");

    private async Task OpenEditorAsync(string text = "")
    {
        Tree.File("people/john.md", "# John Doe\n\nphone:: +43 660\n");
        Tree.File("people/anna.md", "# Anna");
        Tree.Keywords("people", Cfg.Keywords("", ("john.md", "{ \"name\": \"@johndoe\" }"), ("anna.md", "{ \"name\": \"@anna\" }")));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/people\" }]"));
        // (A file of its own for each test: what isn't saved of the one before would be restored)
        string page = $"docs/{Guid.NewGuid():N}.md";
        Tree.File(page, text);
        await OpenAsync($"/{page}?edit");
        await Expect(Page.Locator("#editor .view-lines")).ToBeVisibleAsync();
        await Page.Locator("#editor .view-lines").ClickAsync();
        await Page.Keyboard.PressAsync("Control+End");
    }

    private Task<string> TextAsync() => Page.EvaluateAsync<string>("editor.getModel().getValue(1)");

    [Fact]
    public async Task A_keyword_its_field_and_its_type_are_suggested_one_after_the_other()
    {
        await OpenEditorAsync();
        await Page.Keyboard.TypeAsync("Ask @");
        await Expect(Suggested).ToHaveCountAsync(2);
        // By the title as well
        await Page.Keyboard.TypeAsync("doe");
        await Expect(Suggested).ToHaveCountAsync(1);
        await Expect(Selected).ToContainTextAsync("@johndoe");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("Ask @johndoe", await TextAsync());

        await Page.Keyboard.TypeAsync("#");
        await Expect(Suggested.First).ToContainTextAsync("+43 660");
        await Page.Keyboard.TypeAsync("ph");
        await Expect(Selected).ToContainTextAsync("#phone");
        await Page.Keyboard.PressAsync("Tab");
        await Page.Keyboard.TypeAsync(":");
        await Expect(Suggested).ToHaveCountAsync(3);
        await Page.Keyboard.TypeAsync("l");
        await Expect(Selected).ToContainTextAsync(":link");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("Ask @johndoe#phone:link", await TextAsync());
    }

    [Fact]
    public async Task What_the_file_itself_has_is_suggested_but_not_where_a_heading_starts()
    {
        await OpenEditorAsync("# Me\n\nphone:: 12\n\n");
        await Page.Keyboard.TypeAsync("Call #");
        await Expect(Suggested.First).ToBeVisibleAsync();
        await Page.Keyboard.TypeAsync("ph");
        await Expect(Selected).ToContainTextAsync("#phone");
        await Page.Keyboard.PressAsync("Tab");
        await Page.Keyboard.TypeAsync(" of $");
        await Expect(Suggested.First).ToBeVisibleAsync();
        await Page.Keyboard.TypeAsync("ti");
        await Expect(Selected).ToContainTextAsync("$title");
        await Page.Keyboard.PressAsync("Tab");
        Assert.EndsWith("Call #phone of $title", await TextAsync());

        // Asked for, they are there too
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("#");
        await Page.WaitForTimeoutAsync(700);
        await Expect(Suggested).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Control+Space");
        await Expect(Suggested.First).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_path_goes_on_after_a_directory_was_taken()
    {
        await OpenEditorAsync();
        await Page.Keyboard.TypeAsync("See /");
        await Expect(Suggested.First).ToBeVisibleAsync();
        await Page.Keyboard.TypeAsync("peo");
        await Expect(Selected).ToContainTextAsync("people/");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Suggested).ToHaveCountAsync(2);
        await Page.Keyboard.TypeAsync("john");
        await Expect(Selected).ToContainTextAsync("john.md");
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("$");
        await Expect(Suggested.First).ToContainTextAsync("John Doe");
        await Page.Keyboard.TypeAsync("ti");
        await Expect(Selected).ToContainTextAsync("$title");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("See /people/john.md$title", await TextAsync());
    }

    [Fact]
    public async Task Enter_right_after_a_colon_still_starts_a_line_and_goes_on_with_the_list()
    {
        await OpenEditorAsync();
        await Page.Keyboard.TypeAsync("- ask @johndoe:");
        await Expect(Suggested).ToHaveCountAsync(3);
        await Expect(Selected).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Suggested).ToHaveCountAsync(0);
        Assert.Equal("- ask @johndoe:\n- ", await TextAsync());

        // Unless one is selected with the arrow keys
        await Page.Keyboard.TypeAsync("@johndoe:");
        await Expect(Suggested).ToHaveCountAsync(3);
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(Selected).ToHaveCountAsync(1);
        await Page.Keyboard.PressAsync("Enter");
        Assert.Matches("\n- @johndoe:(default|link|inplace)$", await TextAsync());
    }

    [Fact]
    public async Task Enter_after_one_that_is_written_out_starts_a_line()
    {
        await OpenEditorAsync();
        await Page.Keyboard.TypeAsync("- ask @");
        await Expect(Suggested).ToHaveCountAsync(2);
        await Page.Keyboard.TypeAsync("johndoe");
        await Expect(Selected).ToContainTextAsync("@johndoe");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("- ask @johndoe\n- ", await TextAsync());
    }

    [Fact]
    public async Task Ordinary_text_and_code_ask_for_nothing()
    {
        await OpenEditorAsync("```\n");
        List<string> asked = [];
        Page.Request += (_, request) =>
        {
            if (request.Url.EndsWith("?suggestions", StringComparison.Ordinal))
                asked.Add(request.PostData ?? "");
        };
        await Page.Keyboard.TypeAsync("@john ./");
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("```");
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("and/or https://example.com phone:: ## x : ");
        // (What is asked after them is the only thing that was, but for the word before a colon)
        await Page.Keyboard.TypeAsync("@");
        await Expect(Suggested).ToHaveCountAsync(2);
        Assert.Equal(["https:", "phone:", "#", "@"], asked);
    }

    [Fact]
    public async Task Ctrl_Space_finds_a_keyword_without_what_it_starts_with()
    {
        await OpenEditorAsync("john");
        await Page.Keyboard.PressAsync("Control+Space");
        await Expect(Selected).ToContainTextAsync("@johndoe");
        await Page.Keyboard.PressAsync("Enter");
        Assert.Equal("@johndoe", await TextAsync());
    }
}
