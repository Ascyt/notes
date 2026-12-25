using Microsoft.Playwright;

namespace Notes.Tests.Ui.Editor;

/// <summary>The cursors of the others who edit a file live, in both editors (remote-cursors.ts, remote-cursors-simple.ts).</summary>
public sealed class OthersCursorsUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private const string Text = "first line\nsecond line\nthird line";

    private readonly string _path = "team/cursors-" + Guid.NewGuid().ToString("N") + ".md";
    private ILocator Carets => Page.Locator(".remote-caret:visible");
    private ILocator Shades => Page.Locator(".remote-selection:visible");

    /// <summary>Carol's page of the file, in the simple editor, with this selected. The file is open live there once this returns.</summary>
    private async Task<IPage> OpenAsCarolAsync(int anchor, int head)
    {
        _ = Tree.File(_path, Text);
        IBrowserContext context = await NewContextAsync(Users.Carol);
        IPage page = await context.NewPageAsync();
        _ = await page.GotoAsync($"/{_path}?edit&editor=simple");
        await Expect(page.Locator("#autosave-button.text-success")).ToBeVisibleAsync();
        await SelectAsync(page, anchor, head);
        return page;
    }

    private static Task SelectAsync(IPage page, int anchor, int head)
        => page.EvaluateAsync("([anchor, head]) => simpleEditor.select(anchor, head)", new[] { anchor, head });

    /// <param name="editor">The editor it opens in; without one it is the code editor, and can be switched.</param>
    private async Task OpenAsAliceAsync(string? editor = null)
    {
        await OpenAsync($"/{_path}?edit" + (editor is null ? "" : "&editor=" + editor));
        if (editor != "simple")
            await WaitForEditorAsync();
        await Expect(Page.Locator("#autosave-button.text-success")).ToBeVisibleAsync();
    }

    /// <summary>Waits until the only cursor of the others is drawn at this place of the text.</summary>
    private async Task ExpectCaretAtAsync(int place)
        => await Page.WaitForFunctionAsync("""
            place => {
                const carets = [...document.querySelectorAll('.remote-caret')].filter(caret => caret.offsetParent);
                if (carets.length !== 1)
                    return false;
                const { left, top, height } = carets[0].getBoundingClientRect();
                if (!document.getElementById('simple-editor').hidden) {
                    const there = simpleEditor.view.coordsAtPos(place);
                    return Math.abs(there.left - left) < 2 && Math.abs(there.top - top) < 2;
                }
                const there = editor.getScrolledVisiblePosition(editor.getModel().getPositionAt(place));
                const frame = editor.getDomNode().getBoundingClientRect();
                return Math.abs(frame.left + there.left - left) < 3 && Math.abs(frame.top + there.top - top) < 3;
            }
            """, place);

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task The_cursor_of_someone_who_was_there_before_is_shown_and_follows(string editor)
    {
        IPage carol = await OpenAsCarolAsync(17, 17);
        // (Sent a moment after it moved)
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await OpenAsAliceAsync(editor);
        await ExpectCaretAtAsync(17);

        await SelectAsync(carol, 26, 26);
        await ExpectCaretAtAsync(26);

        // What Alice writes before it moves it along
        await Page.EvaluateAsync("() => document.getElementById('simple-editor').hidden ? editor.focus() : simpleEditor.focus()");
        await Page.Keyboard.PressAsync("Control+Home");
        await Page.Keyboard.TypeAsync("new ");
        await ExpectCaretAtAsync(30);

        await carol.Context.DisposeAsync();
        await Expect(Carets).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task Someone_who_comes_later_is_shown_before_they_move(string editor)
    {
        _ = Tree.File(_path, Text);
        await OpenAsAliceAsync(editor);
        IPage carol = await OpenAsCarolAsync(0, 0);
        await ExpectCaretAtAsync(0);
        await carol.Context.DisposeAsync();
    }

    [Fact]
    public async Task A_selection_is_shaded_and_stays_when_the_editor_is_switched()
    {
        // Backwards, so that the cursor is at its start
        IPage carol = await OpenAsCarolAsync(17, 11);
        await OpenAsAliceAsync();
        await Expect(Shades).ToHaveCountAsync(1);
        await ExpectCaretAtAsync(11);

        foreach (string shown in new[] { "#simple-editor", "#editor" })
        {
            await Page.Locator("#simple-view-button").ClickAsync();
            await Expect(Page.Locator(shown)).ToBeVisibleAsync();
            await Expect(Shades).ToHaveCountAsync(1);
            await ExpectCaretAtAsync(11);
        }
        await carol.Context.DisposeAsync();
    }

    [Fact]
    public async Task In_the_simple_editor_the_name_shows_near_the_cursor_and_a_click_there_goes_to_the_text()
    {
        IPage carol = await OpenAsCarolAsync(17, 17);
        await OpenAsAliceAsync("simple");
        await ExpectCaretAtAsync(17);
        ILocator name = Page.Locator(".remote-caret-name");
        await Expect(name).ToBeHiddenAsync();

        LocatorBoundingBoxResult caret = (await Carets.BoundingBoxAsync())!;
        await Page.Mouse.ClickAsync(caret.X + 1, caret.Y + caret.Height / 2);
        await Expect(name).ToBeVisibleAsync();
        Assert.Equal(17, await Page.EvaluateAsync<int>("() => simpleEditor.getSelection().start"));

        await Page.Mouse.MoveAsync(caret.X + 100, caret.Y + caret.Height / 2);
        await Expect(name).ToBeHiddenAsync();
        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(name).ToBeVisibleAsync();
        await Page.Keyboard.UpAsync("ControlRight");
        await carol.Context.DisposeAsync();
    }

    [Fact]
    public async Task What_is_written_while_the_others_cursor_moves_is_neither_changed_nor_undone_by_it()
    {
        IPage carol = await OpenAsCarolAsync(17, 17);
        await OpenAsAliceAsync("simple");
        await ExpectCaretAtAsync(17);
        await SimpleEditor.FocusAsync();
        await Page.Keyboard.PressAsync("Control+End");
        foreach (char letter in "abcdef")
        {
            await Page.Keyboard.TypeAsync(letter.ToString());
            await SelectAsync(carol, letter - 'a', letter - 'a');
        }
        await ExpectCaretAtAsync(5);
        await ExpectSimpleTextAsync(Text + "abcdef");
        for (int i = 0; i < 6; i++)
            await Page.Keyboard.PressAsync("Control+z");
        await ExpectSimpleTextAsync(Text);
        await carol.Context.DisposeAsync();
    }
}
