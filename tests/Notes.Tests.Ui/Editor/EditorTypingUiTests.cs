using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>What helps typing in the editor of a file: the indent buttons of the simple view (text-indent.ts), and the code editor's suggestions.</summary>
public sealed class EditorTypingUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    // A file of its own for each test: the app keeps one that was edited live for a while after its page is gone, so a test could be shown the
    // text of the one before
    private readonly string _path = "docs/indent-" + Guid.NewGuid().ToString("N") + ".md";

    private ILocator IndentButton => Page.Locator("#indent-button");
    private ILocator OutdentButton => Page.Locator("#outdent-button");

    private async Task SelectAsync(int start, int end)
        => await SelectInSimpleEditorAsync(start, end);

    private async Task<int[]> SelectionAsync()
        => await Page.EvaluateAsync<int[]>("() => { const { start, end } = simpleEditor.getSelection(); return [start, end]; }");

    [Fact]
    public async Task The_indent_buttons_are_only_there_in_the_simple_view()
    {
        _ = Tree.File(_path, "text\n");
        await OpenAsync($"/{_path}?edit");
        await WaitForEditorAsync();
        await Expect(IndentButton).ToBeHiddenAsync();
        await Expect(OutdentButton).ToBeHiddenAsync();

        await Page.Locator("#simple-view-button").ClickAsync();
        await Expect(IndentButton).ToBeVisibleAsync();
        await Expect(OutdentButton).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Indenting_at_the_cursor_goes_to_the_next_tab_stop_and_keeps_the_focus()
    {
        _ = Tree.File(_path, "ab\n");
        await OpenAsync($"/{_path}?edit");
        _ = await Page.EvaluateAsync("() => toggleSimpleView()");
        await SimpleEditor.FocusAsync();
        await SelectAsync(1, 1);

        await IndentButton.ClickAsync();
        await ExpectSimpleTextAsync("a   b\n");
        Assert.Equal(new[] { 4, 4 }, await SelectionAsync());
        await Expect(SimpleEditor).ToBeFocusedAsync();

        // Outdenting takes indents from the start of the line only (as Shift+Tab in the code editor), here two spaces back to the tab stop
        await OutdentButton.ClickAsync();
        await ExpectSimpleTextAsync("a   b\n");
        _ = await Page.EvaluateAsync("() => { simpleEditor.setText('      ab\\n'); simpleEditor.select(7, 7); }");
        await OutdentButton.ClickAsync();
        await ExpectSimpleTextAsync("    ab\n");
        Assert.Equal(new[] { 5, 5 }, await SelectionAsync());
    }

    [Fact]
    public async Task Indenting_a_selection_over_several_lines_indents_each_of_them()
    {
        _ = Tree.File(_path, "one\ntwo\n\nthree\n");
        // (With auto-save, Save is hidden)
        await OpenAsync($"/{_path}?edit&autosave=false");
        _ = await Page.EvaluateAsync("() => toggleSimpleView()");
        await SimpleEditor.FocusAsync();
        await SelectAsync(1, "one\ntwo\n\nth".Length);

        await IndentButton.ClickAsync();
        await ExpectSimpleTextAsync("    one\n    two\n\n    three\n");
        Assert.Equal(new[] { 5, "    one\n    two\n\n    th".Length }, await SelectionAsync());
        await Expect(Page.Locator("#save-button")).ToHaveAttributeAsync("data-disabled-reason", "");

        await OutdentButton.ClickAsync();
        await ExpectSimpleTextAsync("one\ntwo\n\nthree\n");
    }

    [Fact]
    public async Task A_text_indented_with_tabs_is_indented_with_tabs()
    {
        _ = Tree.File(_path, "\tone\ntwo\n");
        await OpenAsync($"/{_path}?edit");
        _ = await Page.EvaluateAsync("() => toggleSimpleView()");
        await SimpleEditor.FocusAsync();
        await SelectAsync("\tone\n".Length, "\tone\n".Length);

        await IndentButton.ClickAsync();
        await ExpectSimpleTextAsync("\tone\n\ttwo\n");
    }

    [Theory]
    [InlineData("docs/prose.md", false)]
    [InlineData("docs/prose.txt", false)]
    [InlineData("docs/data.json", true)]
    public async Task Words_are_only_suggested_where_the_text_is_not_prose(string path, bool suggestsWords)
    {
        _ = Tree.File(path, "{}");
        await OpenAsync("/" + path + "?edit");
        await WaitForEditorAsync();
        string setting = await Page.EvaluateAsync<string>("() => String(window.editor.getRawOptions().wordBasedSuggestions)");
        Assert.Equal(suggestsWords, setting != "off");
    }
}
