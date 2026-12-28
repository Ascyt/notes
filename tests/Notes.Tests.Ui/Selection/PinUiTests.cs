using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Selection;

/// <summary>Pinning from the card of the selection (_PinButton.cshtml).</summary>
public sealed partial class PinUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Menu => Page.Locator("#selection-pin-menu");
    private ILocator Direct => Page.Locator("#selection-pin");
    private ILocator PinnedRow(string path) => Page.Locator($"#pinned-group tr.entry-row[data-path='{path}']");

    [GeneratedRegex(@"\S")]
    private static partial Regex Something();

    /// <summary>Alice may change the configuration of /docs.</summary>
    private void Permit() => Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));

    private async Task SelectAsync(string address, string path)
    {
        await OpenAsync(address);
        await Page.Locator($"tr.entry-row[data-path='{path}'] .entry-select").CheckAsync();
        // (Once the server's answer is there, the buttons have their shortcuts)
        await Expect(Page.Locator("#selection-clear")).ToHaveAttributeAsync("key", Something());
    }

    [Fact]
    public async Task The_menu_pins_for_everyone_or_for_the_user_by_keyboard_and_the_selection_stays()
    {
        Permit();
        await SelectAsync("/docs", "docs/a.md");
        await Expect(Menu).ToBeVisibleAsync();
        await Expect(Direct).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("Shift+P");
        await Expect(Page.Locator("#selection-pin-group [data-choice=me]")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("Enter");

        await Expect(PinnedRow("docs/a.md")).ToBeVisibleAsync();
        await Expect(ToastOf("success")).ToBeVisibleAsync();
        Assert.Contains("\"pinned\": true", Tree.ReadConfig("docs"));
        // It is still selected, and what can be done now is to unpin it
        await Expect(PinnedRow("docs/a.md").Locator(".entry-select")).ToBeCheckedAsync();
        await Expect(Menu.Locator(".fa-thumbtack-slash")).ToBeVisibleAsync();
        await Expect(Page.Locator("#selection-clear")).ToHaveAttributeAsync("key", Something());

        await Page.Keyboard.PressAsync("Shift+P");
        await Expect(Page.Locator("#selection-pin-group [data-choice=me]")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(PinnedRow("docs/a.md")).ToHaveCountAsync(0);
        Assert.Contains("\"pinned\": true", Tree.ReadConfig("docs"));
    }

    [Fact]
    public async Task Without_the_permission_there_is_only_a_button_for_the_user()
    {
        await SelectAsync("/docs", "docs/nested");
        await Expect(Direct).ToBeVisibleAsync();
        await Expect(Menu).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("Shift+P");

        await Expect(PinnedRow("docs/nested")).ToBeVisibleAsync();
        await Expect(Direct.Locator(".fa-thumbtack-slash")).ToBeVisibleAsync();
        await Direct.ClickAsync();
        await Expect(PinnedRow("docs/nested")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task In_another_directory_there_is_none_and_what_is_forced_says_so()
    {
        await SelectAsync("/docs", "docs/a.md");
        await OpenAsync("/team");
        await Expect(Page.Locator("#selection-copy")).ToBeVisibleAsync();
        await Expect(Page.Locator("#selection-pin-group")).ToBeHiddenAsync();

        Tree.Config("docs/nested", Cfg.Folder(Cfg.Perms()).Insert(1, "\"forcedOptions\": { \"pinned\": true },"));
        await OpenAsync("/docs");
        await Page.Locator("#selection-clear").ClickAsync();
        await Expect(Page.Locator("#selection-bar")).ToBeHiddenAsync();
        await PinnedRow("docs/nested").Locator(".entry-select").CheckAsync();
        await ExpectDisabledWithReason(Direct);
    }
}
