using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>The dialog with what there is to know about an entry (information.ts), and F1, which opens and closes it.</summary>
public sealed class InformationUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Dialog => Page.Locator("#information-modal");

    [Theory]
    [InlineData("/docs/a.md", "/docs/a.md")]
    [InlineData("/docs", "/docs")]
    public async Task F1_opens_and_closes_it(string address, string path)
    {
        await OpenAsync(address);
        await Page.Keyboard.PressAsync("F1");
        await Expect(Dialog).ToBeVisibleAsync();
        await Expect(Dialog.GetByRole(AriaRole.Cell, new() { Name = path, Exact = true })).ToBeVisibleAsync();
        // The times are written by the browser
        await Expect(Dialog.Locator("time").First).ToContainTextAsync("20");
        await Expect(Dialog).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("show"));
        await Page.WaitForFunctionAsync("() => document.querySelector('#information-modal').contains(document.activeElement)");

        await Page.Keyboard.PressAsync("F1");
        await Expect(Dialog).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task While_writing_it_opens_too_and_typing_goes_on_where_it_was(string editor)
    {
        string path = "docs/information-" + Guid.NewGuid().ToString("N") + ".md";
        _ = Tree.File(path, "text");
        await OpenAsync($"/{path}?edit&autoSave=false&editor={editor}");
        if (editor == "code")
        {
            await WaitForEditorAsync();
            await Page.Locator(".monaco-editor .view-lines").First.ClickAsync();
        }
        else
            await Page.Locator("#simple-editor").ClickAsync();
        await Page.Keyboard.PressAsync("Control+Home");
        await Page.Keyboard.TypeAsync("a");

        await Page.Keyboard.PressAsync("F1");
        await Expect(Dialog).ToBeVisibleAsync();
        // (Not Monaco's list of commands)
        await Expect(Page.Locator(".quick-input-widget:visible")).ToHaveCountAsync(0);
        await Page.WaitForFunctionAsync("() => document.querySelector('#information-modal').contains(document.activeElement)");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);
        await Page.Keyboard.TypeAsync("b");

        Assert.Equal("abtext", await Page.EvaluateAsync<string>("() => shownEditor.read().text"));
    }
}
