using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.KillSwitch;
using Notes.Features.Operations;
using Notes.Features.Operations.Switching;

namespace Notes.Tests.Ui.Operations;

/// <summary>The switch for all storage operations in the dialog of the kill switch, and what the other pages show of it (_Operations.ts).</summary>
public sealed class OperationsSwitchUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private StorageOperations Operations => App.Services.GetRequiredService<StorageOperations>();

    [Fact]
    public async Task An_admin_switches_them_off_and_on_and_the_open_pages_follow()
    {
        IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage page = await admin.NewPageAsync();
        try
        {
            // Another user's page, which has nothing to show of the operations
            await OpenAsync("/docs");
            await Expect(Page.Locator("#operations-button")).ToBeHiddenAsync();

            _ = await page.GotoAsync("/");
            await page.Locator("#kill-switch-button").ClickAsync();
            ILocator box = page.Locator("#operations-switch");
            await Expect(box).ToBeCheckedAsync();
            await box.ClickAsync();

            await Eventually(() => !Operations.AreSwitchedOn, "they are switched off");
            await Expect(Page.Locator("#operations-button [data-operations-off-mark]")).ToBeVisibleAsync();
            await Page.Locator("#operations-button").ClickAsync();
            await Expect(Page.Locator("#operations-switched-off")).ToBeVisibleAsync();

            // Enter switches: it doesn't send the form around it, which would shut down the site
            await Expect(box).ToBeEnabledAsync();
            await Expect(box).ToBeFocusedAsync();
            await page.Keyboard.PressAsync("Enter");
            await Expect(box).ToBeCheckedAsync();
            await Eventually(() => Operations.AreSwitchedOn, "they are switched on");
            Assert.False(App.Services.GetRequiredService<KillSwitchService>().IsEngaged);
            await Expect(page.Locator("#kill-switch-modal")).ToBeVisibleAsync();

            // The open dialog and the button follow
            await Expect(Page.Locator("#operations-switched-off")).ToHaveCountAsync(0);
            await Expect(Page.Locator("#operations-button")).ToBeHiddenAsync();
        }
        finally
        {
            _ = App.Services.GetRequiredService<StorageOperationsSwitch>().Set(on: true, "the test");
        }
    }

    [Fact]
    public async Task What_is_refused_meanwhile_says_why()
    {
        StorageOperationsSwitch storageSwitch = App.Services.GetRequiredService<StorageOperationsSwitch>();
        try
        {
            _ = storageSwitch.Set(on: false, "the test");
            await OpenAsync("/docs/a.md");
            // Rendered with the page, before the server tells anything
            await Expect(Page.Locator("#operations-button [data-operations-off-mark]")).ToBeVisibleAsync();

            await Page.Locator("#rename-input").FillAsync("b.md");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(Page.Locator(".toast-card").Filter(new() { HasText = new OperationTexts().SwitchedOff })).ToBeVisibleAsync();
            Assert.True(Tree.Exists("docs/a.md"));
        }
        finally
        {
            _ = storageSwitch.Set(on: true, "the test");
        }
    }
}
