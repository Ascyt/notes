using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>A toolbar (here that of the editor) where its icons don't fit: it scrolls sideways, also with the keyboard.</summary>
public sealed class ToolbarUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task A_button_that_is_scrolled_out_has_no_hint_until_it_is_focused_into_view()
    {
        await Page.SetViewportSizeAsync(200, 800);
        await OpenAsync("/docs/a.md?edit");
        ILocator lastButton = Page.Locator("#editor-help-button");
        ILocator itsHint = Page.Locator(".key-hint").GetByText("⎈F1", new LocatorGetByTextOptions { Exact = true });
        await Expect(lastButton).Not.ToBeInViewportAsync();

        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(Page.Locator(".key-hint").First).ToBeVisibleAsync();
        await Expect(itsHint).ToHaveCountAsync(0);
        await Page.Keyboard.UpAsync("ControlRight");

        await lastButton.FocusAsync();
        await Expect(lastButton).ToBeInViewportAsync();
        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(itsHint).ToHaveCountAsync(1);
        await Page.Keyboard.UpAsync("ControlRight");
    }
}
