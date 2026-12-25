using Microsoft.Playwright;

namespace Notes.Tests.Ui.Lists;

/// <summary>The definition of a list (ListDefinitionView.cshtml) and what its items say about not following it (_ItemProblems.cshtml).</summary>
public sealed class ListUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private const string File = "docs/" + ListDefinitions.FileName;
    private const string Fields = "\"born\": { \"type\": \"line\", \"title\": \"Birthday\", \"required\": true }";
    private const string UnderlinedLines =
        "() => monaco.editor.getModelMarkers({ owner: 'list-definition' }).map(marker => marker.startLineNumber).join()";

    private ILocator Notice => Page.Locator("#item-problems");

    private Task SetEditorAsync(string text) => Page.EvaluateAsync("text => window.editor.setValue(text)", text);

    [Fact]
    public async Task A_directory_is_made_a_list_and_an_ordinary_one_again()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));
        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("l");
        await Page.WaitForURLAsync("**/docs?listdef");
        await WaitForEditorAsync();
        await ExpectDisabledWithReason(Page.Locator("#delete-definition-button"));

        // Its own example is offered, and can be saved as it is
        Assert.Contains("\"fields\"", await Page.EvaluateAsync<string>("() => window.editor.getValue()"));
        await SetEditorAsync("{");
        await Page.Locator("#save-button").ClickAsync();
        await Expect(Page.Locator("#config-errors")).ToBeVisibleAsync();
        Assert.False(Tree.Exists(File));

        await SetEditorAsync(ListDefinitions.Of(Fields));
        await Page.Locator("#save-button").ClickAsync();
        await Expect(Page.Locator("#config-errors")).ToBeHiddenAsync();
        await Eventually(() => Tree.Exists(File), "the definition is saved");
        await ExpectDisabledWithReason(Page.Locator("#save-button"));

        // Deleting asks first, and what isn't saved doesn't hold it up
        await SetEditorAsync("{ ");
        await Page.Locator("#delete-definition-button").ClickAsync();
        await Expect(Page.Locator("#delete-definition-confirm")).ToBeVisibleAsync();
        Assert.True(Tree.Exists(File));
        await Page.Locator("#delete-definition-confirm").ClickAsync();
        await Page.WaitForURLAsync("**/docs");
        Assert.False(Tree.Exists(File));
        await Expect(ToastOf("success")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_new_item_starts_in_its_heading()
    {
        _ = Tree.File(File, ListDefinitions.Of(Fields));
        await OpenAsync("/docs");
        await Page.Locator("button[formaction='?create=file']").ClickAsync();
        await Page.WaitForURLAsync(url => url.Contains("?edit"));
        await WaitForEditorAsync();

        _ = await Page.WaitForFunctionAsync("() => window.editor.hasTextFocus() && window.editor.getPosition().column === 3");
        await Page.Keyboard.TypeAsync("John");
        Assert.StartsWith("# John\n\nborn:: ", await Page.EvaluateAsync<string>("() => window.editor.getValue().replaceAll('\\r', '')"));
    }

    [Fact]
    public async Task The_editor_says_what_does_not_follow_the_definition_while_it_is_written()
    {
        _ = Tree.File(File, ListDefinitions.Of(Fields));
        _ = Tree.File("docs/a.md", "# John\n\nborn:: 1990\n\nphone:: 1\n");
        await OpenAsync("/docs/a.md?edit");
        await WaitForEditorAsync();
        await Expect(Notice.Locator("[data-line]")).ToHaveCountAsync(1);
        _ = await Page.WaitForFunctionAsync($"() => ({UnderlinedLines})() === '5'");

        await Notice.Locator("[data-line='5']").ClickAsync();
        _ = await Page.WaitForFunctionAsync("() => window.editor.hasTextFocus() && window.editor.getPosition().lineNumber === 5");

        await SetEditorAsync("# John\n\nborn::\n");
        await Expect(Notice.Locator("[data-line='3']")).ToBeVisibleAsync();
        await Expect(Notice.Locator("[data-line]")).ToHaveCountAsync(1);
        _ = await Page.WaitForFunctionAsync($"() => ({UnderlinedLines})() === '3'");

        await SetEditorAsync("# John\n\nborn:: 1990\n");
        await Expect(Notice).ToBeHiddenAsync();
        _ = await Page.WaitForFunctionAsync($"() => ({UnderlinedLines})() === ''");
    }

    [Fact]
    public async Task The_shown_file_has_the_notice_and_follows_what_is_saved()
    {
        _ = Tree.File(File, ListDefinitions.Of(Fields));
        _ = Tree.File("docs/a.md", "# John\n\nphone:: 1\n");
        await OpenAsync("/docs/a.md");
        await Expect(Notice.Locator("[data-line]")).ToHaveCountAsync(2);

        IPage other = await Context.NewPageAsync();
        _ = await other.GotoAsync("/docs/a.md?edit");
        _ = await other.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        await other.EvaluateAsync("() => window.editor.setValue('# John\\n\\nborn:: 1990\\n')");
        await other.Keyboard.PressAsync("Control+s");

        await Expect(Notice).ToBeHiddenAsync();
        await Expect(Page.Locator("dt")).ToHaveTextAsync("Birthday");
    }
}
