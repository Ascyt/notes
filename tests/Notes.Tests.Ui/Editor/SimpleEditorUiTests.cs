using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>What the simple editor of a file (simple-editor.ts) does as any text field does.</summary>
public sealed class SimpleEditorUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private async Task OpenSimpleEditorAsync(string contents)
    {
        string path = "docs/simple-" + Guid.NewGuid().ToString("N") + ".md";
        _ = Tree.File(path, contents);
        await OpenAsync($"/{path}?edit&editor=simple&autoSave=false");
        await SimpleEditor.FocusAsync();
    }

    [Fact]
    public async Task What_someone_else_changes_moves_the_cursor_along_and_is_not_undone()
    {
        await OpenSimpleEditorAsync("one two");
        await Page.Keyboard.PressAsync("Control+End");
        await Page.Keyboard.TypeAsync("!");

        await Page.EvaluateAsync("() => simpleEditor.applyRemote(new TextOperation().insert('new ').retain(4).delete(3).insert('2').retain(1))");
        await ExpectSimpleTextAsync("new one 2!");
        await Page.Keyboard.TypeAsync("?");
        await ExpectSimpleTextAsync("new one 2!?");

        // (Twice: whether both characters are one step depends on how quickly they were typed. A third would find nothing of the user's)
        for (int i = 0; i < 3; i++)
            await Page.Keyboard.PressAsync("Control+z");
        await ExpectSimpleTextAsync("new one 2");
        for (int i = 0; i < 3; i++)
            await Page.Keyboard.PressAsync("Control+y");
        await ExpectSimpleTextAsync("new one 2!?");
    }

    [Fact]
    public async Task Enter_does_not_indent_by_itself_and_escape_leaves_the_editor()
    {
        await OpenSimpleEditorAsync("    code");
        await Page.Keyboard.PressAsync("Control+End");
        await Page.Keyboard.PressAsync("Enter");
        await Page.Keyboard.TypeAsync("x");
        await ExpectSimpleTextAsync("    code\nx");

        await Page.Keyboard.PressAsync("Escape");
        await Expect(SimpleEditor).Not.ToBeFocusedAsync();
    }

    [Fact]
    public async Task All_of_a_long_file_is_copied_and_not_only_what_is_shown()
    {
        string text = string.Join("\n", Enumerable.Range(1, 3000).Select(i => "line " + i));
        await OpenSimpleEditorAsync(text);
        await Page.Keyboard.PressAsync("Control+a");

        string? copied = await Page.EvaluateAsync<string?>("""
            () => {
                const transfer = new DataTransfer();
                simpleEditor.view.contentDOM.dispatchEvent(new ClipboardEvent('copy', { bubbles: true, cancelable: true, clipboardData: transfer }));
                return transfer.getData('text/plain');
            }
            """);

        Assert.Equal(text, copied);
    }

    [Fact]
    public async Task A_file_that_can_not_be_changed_can_be_selected_but_not_typed_into()
    {
        Tree.Config("readonly", Cfg.Folder(Cfg.Perms(rwReadOnly: ["g:team"])));
        _ = Tree.File("readonly/view.txt", "view");
        await OpenAsync("/readonly/view.txt?editor=simple");
        await SimpleEditor.FocusAsync();
        await Page.Keyboard.TypeAsync("x");
        await Page.Keyboard.PressAsync("Control+a");

        Assert.Equal("view", await SimpleTextAsync());
        Assert.Equal("view", (await Page.EvaluateAsync<string>("() => getSelection().toString()")).Trim());
    }
}
