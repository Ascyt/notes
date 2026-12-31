using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>What waits for the server shows that it does (principle 13): each request is held back until its spinner was seen.</summary>
public sealed class SpinnerUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    protected override TestUser User => Users.Admin;

    /// <summary>Does it, sees the spinner in the element, and only then lets the requests with that in their address go on.</summary>
    private async Task ExpectSpinnerAsync(string address, ILocator within, Func<Task> act)
    {
        TaskCompletionSource seen = new();
        await Page.RouteAsync(new Regex(Regex.Escape(address)), async route =>
        {
            await seen.Task;
            await route.ContinueAsync();
        });
        await act();
        await Expect(within.Locator(".spinner-border")).ToBeVisibleAsync();
        seen.SetResult();
    }

    [Fact]
    public async Task Saving_the_keywords()
    {
        await OpenAsync("/docs/a.md");
        await Page.Keyboard.PressAsync("k");
        ILocator dialog = Page.Locator("#keywords-modal");
        await Expect(dialog.Locator(".monaco-editor .view-lines")).ToHaveCountAsync(1);
        await Page.EvaluateAsync("() => monaco.editor.getModels().find(model => model.uri.path === '/keywords/keywords.json').setValue('[{ \"name\": \"a\" }]')");
        ILocator save = dialog.Locator("[data-save]");
        await ExpectSpinnerAsync("?keyword-parts", save, () => save.ClickAsync());
        await Expect(dialog).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Selecting_the_open_file()
    {
        await OpenAsync("/docs/a.md");
        ILocator button = Page.Locator("#select-entry-button");
        await ExpectSpinnerAsync("?selection=add", button, () => button.ClickAsync());
        await Expect(button).ToHaveClassAsync(new Regex("text-primary"));
        await Expect(button.Locator(".spinner-border")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Switching_the_preferences_off()
    {
        await OpenAsync("/_/Account");
        ILocator box = Page.Locator("#enable-preferences");
        await ExpectSpinnerAsync("?enablePreferences=false", Page.Locator("label[for='enable-preferences']"), () => box.ClickAsync());
        await Expect(ToastOf("success")).ToBeVisibleAsync();
        await Expect(box).Not.ToBeCheckedAsync();
    }

    /// <summary>One that sends a form, which nothing but the form itself has to be written for; and it is sent once.</summary>
    [Fact]
    public async Task Creating_a_file()
    {
        await OpenAsync("/docs");
        int before = Directory.GetFiles(Tree.Physical("docs")).Length;
        ILocator button = Page.Locator("button[formaction='?create=file']").First;
        // (Looked at in the same script: Playwright waits for the next page before it does anything else)
        bool[] spins = await button.EvaluateAsync<bool[]>("button => [0, 1].map(() => {"
            + " button.click(); return button.querySelector('.btn-spinner').checkVisibility() && !button.querySelector('.btn-icon').checkVisibility(); })");
        Assert.Equal([true, true], spins);
        await Page.WaitForURLAsync(url => !url.EndsWith("/docs"));
        Assert.Equal(before + 1, Directory.GetFiles(Tree.Physical("docs")).Length);
    }

    /// <summary>The browser asks whether to leave what isn't saved: whoever stays can use the button again.</summary>
    [Fact]
    public async Task A_button_that_leads_away_stops_when_the_page_is_not_left()
    {
        await OpenAsync("/docs?config");
        await Page.EvaluateAsync("() => { window.addEventListener('beforeunload', e => e.preventDefault());"
            + " document.body.insertAdjacentHTML('beforeend', '<form action=\"/\"><button id=\"leaving\">Leave</button></form>'); }");
        Page.Dialog += async (_, dialog) => await dialog.DismissAsync();
        ILocator button = Page.Locator("#leaving");
        await button.ClickAsync();
        await Expect(button).ToHaveAttributeAsync("aria-disabled", "false");
        await Expect(button.Locator(".btn-spinner")).ToBeHiddenAsync();
    }
}
