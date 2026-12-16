using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>Disabled buttons (site.ts) and shortcuts (shortcuts.ts).</summary>
public sealed class ShortcutUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task A_disabled_button_says_why_and_does_nothing_when_clicked()
    {
        // Nothing in drop may be deleted
        await OpenAsync("/drop");
        await Page.Locator("tr.entry-row[data-path='drop/existing.md'] .entry-select").CheckAsync();
        ILocator delete = Page.Locator("#selection-delete");

        await Expect(delete).ToHaveAttributeAsync("aria-disabled", "true");
        await ExpectDisabledWithReason(delete);
        await delete.ClickAsync(new LocatorClickOptions { Force = true }); // as a user would, whatever it looks like
        await Page.Keyboard.PressAsync("Delete");
        await Task.Delay(300, TestContext.Current.CancellationToken);

        await Expect(Page.Locator("#selection-delete-modal")).ToBeHiddenAsync();
        Assert.True(Tree.Exists("drop/existing.md"));
    }

    [Fact]
    public async Task The_kill_switch_asks_first_by_shortcut_too()
    {
        IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage page = await admin.NewPageAsync();
        _ = await page.GotoAsync("/");

        // Not pulled here: that would shut down the app the other tests use (see KillSwitchTests of the integration tests)
        await page.Keyboard.PressAsync("Control+Alt+Shift+Delete");
        await Assertions.Expect(page.Locator("#kill-switch-modal")).ToBeVisibleAsync();
        // Bootstrap takes the focus into the modal once it has faded in, and ignores closing it before that
        _ = await page.WaitForFunctionAsync("() => document.getElementById('kill-switch-modal').contains(document.activeElement)");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#kill-switch-modal")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task A_shortcut_clicks_its_button()
    {
        await OpenAsync("/docs");

        await Page.Keyboard.PressAsync("n"); // Create directory

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/\\d{4}-\\d{2}-\\d{2}_\\d{2}-\\d{2}$"));
        Assert.Equal(2, Directory.GetDirectories(Tree.Physical("docs")).Length);
    }

    [Fact]
    public async Task Plain_shortcuts_do_not_fire_while_typing()
    {
        await OpenAsync("/docs/a.md");

        await Page.Locator("#rename-input").FillAsync("");
        await Page.Locator("#rename-input").PressSequentiallyAsync("new name");

        await Expect(Page.Locator("#rename-input")).ToHaveValueAsync("new name");
        Assert.Single(Directory.GetDirectories(Tree.Physical("docs")));
    }

    [Fact]
    public async Task Holding_right_control_shows_the_shortcuts()
    {
        await OpenAsync("/docs");

        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(Page.Locator(".key-hint").First).ToBeVisibleAsync();
        await Page.Keyboard.UpAsync("ControlRight");

        await Expect(Page.Locator(".key-hint")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Hovering_a_shortcut_shows_it_in_full_and_the_footer_says_so()
    {
        await OpenAsync("/docs");
        ILocator footerHint = Page.Locator("[key-held-text]");

        await Page.Keyboard.DownAsync("ControlRight");
        ILocator hint = Page.Locator(".key-hint").First;
        await hint.HoverAsync();
        await Expect(hint).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("key-hint-expanded"));
        await Expect(footerHint).ToHaveAttributeAsync("data-key-resting-text", new System.Text.RegularExpressions.Regex("."));
        await Page.Keyboard.UpAsync("ControlRight");

        await Expect(footerHint).Not.ToHaveAttributeAsync("data-key-resting-text", new System.Text.RegularExpressions.Regex(".*"));
    }

    [Fact]
    public async Task Shortcuts_are_announced_to_assistive_technology()
    {
        await OpenAsync("/docs/a.md?edit");

        await WaitForEditorAsync();

        // Every shortcut, whichever they are: one announced combination per combination of the key attribute, with the modifiers written out
        string[] mismatches = await Page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll('[key]')]
                .filter(el => {
                    const specs = el.getAttribute('key').split(/\s+/).filter(Boolean);
                    const announced = (el.getAttribute('aria-keyshortcuts') || '').split(' ').filter(Boolean);
                    return announced.length !== specs.length
                        || specs.some((spec, i) => spec.length > 1 && spec[0] === '^' && !announced[i].startsWith('Control+'));
                })
                .map(el => el.id || el.outerHTML.slice(0, 80))
            """);
        Assert.Empty(mismatches);
    }
}
