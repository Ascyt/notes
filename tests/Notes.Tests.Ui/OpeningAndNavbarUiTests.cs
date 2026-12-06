using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui;

/// <summary>Alt and a click on a markdown file of the listing opens its editor; the navbar's icon buttons stay outside the menu on a phone.</summary>
public sealed class OpeningAndNavbarUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task Alt_and_a_click_on_a_markdown_file_opens_its_editor()
    {
        _ = Tree.File("docs/alt/note.md", "# Note");

        await OpenAsync("/docs/alt");
        await Page.Locator("a[href='/docs/alt/note.md']").ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Alt] });

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/alt/note\\.md\\?edit$"));
        await Expect(Page.Locator("#editor")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task A_plain_click_on_a_markdown_file_still_opens_it_rendered()
    {
        _ = Tree.File("docs/alt/plain-click.md", "# Note");

        await OpenAsync("/docs/alt");
        await Page.Locator("a[href='/docs/alt/plain-click.md']").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/alt/plain-click\\.md$"));
        await Expect(Page.Locator("#markdown-preview")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task On_a_phone_the_icon_buttons_stay_outside_the_collapsed_menu()
    {
        await Page.SetViewportSizeAsync(375, 812);

        await OpenAsync("/docs");

        await Expect(Page.Locator("#open-tabs-button")).ToBeVisibleAsync();
        await Expect(Page.Locator("#navbar-menu [data-logout-form]")).ToBeHiddenAsync();
        // ...and from sm up, all of it is shown in one row
        await Page.SetViewportSizeAsync(1200, 800);
        await Expect(Page.Locator("#navbar-menu [data-logout-form]")).ToBeVisibleAsync();
        await Expect(Page.Locator("#open-tabs-button")).ToBeVisibleAsync();
    }
}
