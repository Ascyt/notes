using Microsoft.Playwright;

namespace Notes.Tests.Ui.Markdown;

/// <summary>The page of a file as Markdown for elsewhere (<c>?commonMark</c>): the ways to it, copying, and what isn't saved yet in a peek.</summary>
public sealed class CommonMarkUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private const string EditorText = "() => window.editor?.getValue()";

    private IFrameLocator Peek => Page.FrameLocator("#peek-frame");

    private async Task<string> NewFileAsync(string contents)
    {
        string path = "docs/elsewhere-" + Guid.NewGuid().ToString("N") + ".md";
        _ = Tree.File(path, contents);
        await Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        return "/" + path;
    }

    private Task ExpectClipboardAsync(string expected)
        => Page.WaitForFunctionAsync("async expected => (await navigator.clipboard.readText()).replace(/\\r\\n/g, '\\n') === expected", expected);

    [Fact]
    public async Task The_key_opens_it_and_all_of_it_is_copied()
    {
        string address = await NewFileAsync(". a\n. ==b==");
        await OpenAsync(address);
        await Page.Keyboard.PressAsync("m");
        await Page.WaitForURLAsync("**" + address + "?commonMark");
        await WaitForEditorAsync();
        Assert.Equal("1. a\n2. <mark>b</mark>", await Page.EvaluateAsync<string>(EditorText));

        await Page.Locator("#copy-all-button").ClickAsync();
        await ExpectClipboardAsync("1. a\n2. <mark>b</mark>");

        // Nothing can be typed, and the way back is that of the editor
        await Page.Locator(".monaco-editor .view-lines").First.ClickAsync();
        await Page.Keyboard.TypeAsync("x");
        Assert.Equal("1. a\n2. <mark>b</mark>", await Page.EvaluateAsync<string>(EditorText));
        await Page.Keyboard.PressAsync("Escape");
        await Page.Keyboard.PressAsync("e");
        await Expect(Page.Locator("#markdown-preview li")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task The_simple_editor_shows_and_copies_it_too()
    {
        string address = await NewFileAsync(". a");
        await OpenAsync(address + "?commonMark&editor=simple");
        await Expect(Page.Locator("#simple-editor")).ToHaveValueAsync("1. a");
        await Page.Keyboard.PressAsync("Alt+c");
        await ExpectClipboardAsync("1. a");
    }

    [Fact]
    public async Task Where_the_browser_does_not_copy_the_text_is_selected()
    {
        string address = await NewFileAsync(". a");
        await OpenAsync(address + "?commonMark&editor=simple");
        await Page.EvaluateAsync("() => { navigator.clipboard.writeText = () => Promise.reject(new Error()); }");
        await Page.Locator("#copy-all-button").ClickAsync();
        Assert.Equal("1. a", await Page.EvaluateAsync<string>("() => getSelection().toString()"));
    }

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task From_the_editor_the_peek_has_what_is_not_saved(string editor)
    {
        string address = await NewFileAsync("saved");
        await OpenAsync($"{address}?edit&autoSave=false&editor={editor}");
        if (editor == "code")
            await Page.Locator(".monaco-editor .view-lines").First.ClickAsync();
        else
            await Page.Locator("#simple-editor").ClickAsync();
        await Page.Keyboard.PressAsync("Control+Home");
        await Page.Keyboard.TypeAsync("++new++ ");
        await Expect(Page.Locator("#save-button")).ToHaveAttributeAsync("aria-disabled", "false");

        await Page.Locator("#commonmark-button").ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        await Expect(Page.Locator("#peek-address")).ToHaveTextAsync(address + "?commonMark");
        // (The editor of the peek is the one the browser chooses, not that of the address)
        await Expect(Peek.Locator(".monaco-editor .view-lines").First).ToContainTextAsync("<ins>new</ins>");
        await Peek.Locator("#copy-all-button").ClickAsync();
        await Expect(Peek.Locator(".toast-card").Filter(new() { HasText = "Copied." })).ToBeVisibleAsync();

        // Nothing was edited there: closing it asks nothing, and this page stays as it is, with what was typed
        bool loadedAgain = false;
        Page.Dialog += async (_, dialog) => { loadedAgain = true; await dialog.AcceptAsync(); };
        Page.Request += (_, request) => loadedAgain |= request.IsNavigationRequest && request.Frame == Page.MainFrame;
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator("#peek-modal")).ToHaveCountAsync(0);
        Assert.False(loadedAgain);
        Assert.Equal("saved", Tree.Read(address.TrimStart('/')));
    }
}
