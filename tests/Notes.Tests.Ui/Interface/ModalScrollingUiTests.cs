namespace Notes.Tests.Ui.Interface;

/// <summary>A dialog that is longer than the screen scrolls with the arrow keys as soon as it is open (site.ts).</summary>
public sealed class ModalScrollingUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task The_arrow_keys_scroll_a_dialog_and_not_the_page()
    {
        await Page.SetViewportSizeAsync(800, 300);
        await OpenAsync("/docs?preferences");
        await Page.Locator("#preferences-legend-button").ClickAsync();
        await Expect(Page.Locator("#preferences-legend .modal-body")).ToBeFocusedAsync();
        double pageTop = await Page.EvaluateAsync<double>("() => window.scrollY");

        await Page.Keyboard.PressAsync("ArrowDown");
        _ = await Page.WaitForFunctionAsync("() => document.querySelector('#preferences-legend .modal-body').scrollTop > 0");

        await Page.Keyboard.PressAsync("ArrowUp");
        _ = await Page.WaitForFunctionAsync("() => document.querySelector('#preferences-legend .modal-body').scrollTop === 0");
        Assert.Equal(pageTop, await Page.EvaluateAsync<double>("() => window.scrollY"));
    }

    [Fact]
    public async Task A_click_on_its_frame_keeps_them_scrolling_it()
    {
        await Page.SetViewportSizeAsync(800, 300);
        await OpenAsync("/docs?preferences");
        await Page.Locator("#preferences-legend-button").ClickAsync();

        await Page.Locator("#preferences-legend-title").ClickAsync();

        await Expect(Page.Locator("#preferences-legend .modal-body")).ToBeFocusedAsync();
    }
}
