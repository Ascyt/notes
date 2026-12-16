using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Entries;

/// <summary>Renaming an entry in the breadcrumb of its page.</summary>
public sealed class RenameUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task Renaming_with_enter_goes_to_the_new_name_and_says_so()
    {
        await OpenAsync("/docs/a.md");
        ILocator input = Page.Locator("#rename-input");

        await input.FillAsync("z.md");
        await Expect(Page.Locator("#rename-confirm")).ToBeVisibleAsync();
        await input.PressAsync("Enter");

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/z\\.md$"));
        await Expect(ToastOf("success")).ToBeVisibleAsync();
        Assert.True(Tree.Exists("docs/z.md"));
    }

    [Fact]
    public async Task Escape_resets_the_name()
    {
        await OpenAsync("/docs/a.md");
        ILocator input = Page.Locator("#rename-input");

        await input.FillAsync("other.md");
        await input.PressAsync("Escape");

        await Expect(input).ToHaveValueAsync("a.md");
        await Expect(Page.Locator("#rename-confirm")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task A_refused_rename_shows_what_the_server_says()
    {
        await OpenAsync("/docs/a.md");

        await Page.Locator("#rename-input").FillAsync("nested");
        await Page.Locator("#rename-input").PressAsync("Enter");

        await Expect(ToastOf("danger")).ToBeVisibleAsync();
        Assert.True(Tree.Exists("docs/a.md"));
        await Expect(Page).ToHaveURLAsync(new Regex("/docs/a\\.md$"));
    }

    [Fact]
    public async Task Unsaved_changes_stop_a_rename()
    {
        // (With auto-save, nothing stays unsaved)
        await OpenAsync("/docs/a.md?edit&autosave=false");
        await WaitForEditorAsync();
        await Page.Keyboard.TypeAsync("x");

        await Page.Locator("#rename-input").FillAsync("z.md");
        await Page.Locator("#rename-input").PressAsync("Enter");

        await Expect(ToastOf("warning")).ToBeVisibleAsync();
        Assert.True(Tree.Exists("docs/a.md"));
    }

    [Fact]
    public async Task What_can_not_be_renamed_is_read_only_with_the_reason()
    {
        await OpenAsync("/shelf/item.md");

        await Expect(Page.Locator("#rename-input")).ToHaveAttributeAsync("readonly", "");
        await ExpectDisabledWithReason(Page.Locator("#rename-input"));
    }

    [Fact]
    public async Task A_file_that_may_be_deleted_but_not_renamed_says_why()
    {
        // Alice may delete b.md, but not add anything to nested (and so not give b.md another name there)
        Tree.Config("docs/nested", Cfg.Folder(Cfg.Perms(cdDeny: ["g:team"]), ("b.md", Cfg.Perms(cdAllow: ["g:team"]))));
        await OpenAsync("/docs/nested/b.md");

        await ExpectDisabledWithReason(Page.Locator("#rename-input"));
    }
}
