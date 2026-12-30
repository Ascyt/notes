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

    private const string JohnBefore = "# John\n\nborn:: 1990\nphone:: 1\nfax:: 2\n";

    private async Task OpenDefinitionAsync()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"], rwAllow: ["u:alice"])));
        _ = Tree.File(File, ListDefinitions.Of("\"born\": \"line\", \"phone\": \"line\",\n \"fax\": { \"type\": \"line\" }"));
        _ = Tree.File("docs/john.md", JohnBefore);
        await OpenAsync("/docs?listdef");
        await WaitForEditorAsync();
    }

    private Task<string> DefinitionAsync() => Page.EvaluateAsync<string>("() => window.editor.getValue().replaceAll('\\r', '')");

    /// <summary>Waits until the text is in the definition in the editor.</summary>
    private Task WaitForDefinitionAsync(string text)
        => Page.WaitForFunctionAsync("text => window.editor.getValue().includes(text)", text);

    private Task SelectAsync(string text) => Page.EvaluateAsync("""
        text => {
            const model = window.editor.getModel(), found = model.getValue(1).indexOf(text);
            const [start, end] = [found, found + text.length].map(at => model.getPositionAt(at));
            window.editor.setSelection(new monaco.Range(start.lineNumber, start.column, end.lineNumber, end.column));
            window.editor.focus();
        }
        """, text);

    /// <summary>Selects the text in the editor, and types over it.</summary>
    private async Task TypeOverAsync(string text, string other)
    {
        await SelectAsync(text);
        await Page.Keyboard.TypeAsync(other);
    }

    /// <summary>The same for what has quotes in it, which the editor would close by itself.</summary>
    private async Task ReplaceAsync(string text, string other)
    {
        await SelectAsync(text);
        await Page.EvaluateAsync("text => window.editor.executeEdits('test', [{ range: window.editor.getSelection(), text }])", other);
    }

    [Fact]
    public async Task A_field_whose_name_is_changed_keeps_its_former_name()
    {
        await OpenDefinitionAsync();
        await TypeOverAsync("phone", "mobile");
        Assert.DoesNotContain("renamedFrom", await DefinitionAsync());
        // Once the cursor leaves the name
        await Page.Keyboard.PressAsync("Control+Home");
        const string renamed = "\"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" }";
        await WaitForDefinitionAsync(renamed);

        // Another name still has the one that is saved, and the saved one needs none
        await TypeOverAsync("mobile", "cell");
        await Page.Keyboard.PressAsync("Control+Home");
        await WaitForDefinitionAsync(renamed.Replace("mobile", "cell"));
        await TypeOverAsync("cell", "phone");
        await Page.Keyboard.PressAsync("Control+Home");
        await WaitForDefinitionAsync("\"phone\": { \"type\": \"line\" }");

        // Taken out by hand, it isn't put in again
        await TypeOverAsync("fax", "pager");
        await Page.Keyboard.PressAsync("Control+Home");
        const string pager = ", \"renamedFrom\": \"fax\"";
        await WaitForDefinitionAsync(pager);
        await TypeOverAsync(pager, " ");
        await Page.Keyboard.PressAsync("Control+Home");
        await Page.WaitForTimeoutAsync(200);
        Assert.DoesNotContain("renamedFrom", await DefinitionAsync());
    }

    [Fact]
    public async Task What_is_typed_after_a_renamed_field_does_not_end_up_within_it()
    {
        await OpenDefinitionAsync();
        await TypeOverAsync("phone", "mobile");
        // Right after "line", at once (as with a click)
        await Page.EvaluateAsync("""
            () => {
                const model = window.editor.getModel(), before = '"mobile": "line"';
                const place = model.getPositionAt(model.getValue().indexOf(before) + before.length);
                window.editor.setSelection(new monaco.Range(place.lineNumber, place.column, place.lineNumber, place.column));
            }
            """);
        await WaitForDefinitionAsync("renamedFrom");
        await Page.Keyboard.TypeAsync(" ");
        Assert.Contains("\"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" } ,", await DefinitionAsync());
    }

    [Fact]
    public async Task Saving_a_definition_asks_whether_the_items_follow_it()
    {
        await OpenDefinitionAsync();
        string saved = Tree.Read(File);
        await TypeOverAsync("phone", "mobile");
        await ReplaceAsync(",\n \"fax\": { \"type\": \"line\" }", ", \"email\": \"line\"");
        ILocator dialog = Page.Locator("#definition-changes-modal");
        await Page.Locator("#save-button").ClickAsync();
        await Expect(dialog.Locator("[data-renamed='mobile'][data-items='1']")).ToBeVisibleAsync();
        // (The directory has another file that follows the definition, without any field)
        await Expect(dialog.Locator("[data-added='email'][data-items='2']")).ToBeVisibleAsync();
        await Expect(dialog.Locator("[data-delete-values='fax']")).Not.ToBeCheckedAsync();

        // Cancelled, nothing is saved, and it can still be
        await Page.Keyboard.PressAsync("Escape");
        await Expect(dialog).ToHaveCountAsync(0);
        Assert.Equal(saved, Tree.Read(File));
        await Page.Locator("#save-button").ClickAsync();
        await dialog.Locator("[data-delete-values='fax']").CheckAsync();
        await dialog.Locator("#save-with-items").ClickAsync();
        await Eventually(() => Tree.Read("docs/john.md") == "# John\n\nborn:: 1990\nmobile:: 1\nemail:: \n", "the item is changed");
        await Eventually(() => Tree.Read(File).Contains("mobile"), "the definition is saved");
        await ExpectDisabledWithReason(Page.Locator("#save-button"));

        // The former name is gone from both, and the cursor is where it was
        Assert.DoesNotContain("renamedFrom", Tree.Read(File));
        Assert.Equal(Tree.Read(File), await DefinitionAsync());
        Assert.NotEqual(1, await Page.EvaluateAsync<int>("() => window.editor.getPosition().column"));

        // What was saved is what the next change is one of
        await TypeOverAsync("email", "mail");
        await Page.Locator("#save-button").ClickAsync();
        await dialog.Locator("#save-without-items").ClickAsync();
        await Eventually(() => Tree.Read(File).Contains("\"mail\""), "the definition is saved");
        await ExpectDisabledWithReason(Page.Locator("#save-button"));
        Assert.Contains("email:: ", Tree.Read("docs/john.md"));

        // Nothing to ask where no item would change
        await ReplaceAsync("\"born\": \"line\"", "\"born\": { \"type\": \"line\", \"title\": \"Birthday\" }");
        await Page.Locator("#save-button").ClickAsync();
        await Eventually(() => Tree.Read(File).Contains("\"title\": \"Birthday\""), "the definition is saved");
        await Expect(dialog).ToHaveCountAsync(0);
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
