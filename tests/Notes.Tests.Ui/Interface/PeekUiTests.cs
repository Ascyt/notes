using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>
/// The peek of a page over another one (peek.ts): how it opens, what it shows, and which keys are whose. And the way up, which works in
/// it as well.
/// </summary>
public sealed class PeekUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private static readonly LocatorClickOptions WithShift = new() { Modifiers = [KeyboardModifier.Shift] };

    private ILocator Dialog => Page.Locator("#peek-modal");
    private ILocator Address => Page.Locator("#peek-address");
    private IFrameLocator Peek => Page.FrameLocator("#peek-frame");
    private ILocator LinkTo(string address) => Page.Locator($".entry-row a[href='{address}']");

    private async Task OpenPeekAsync(ILocator link, string address)
    {
        await link.ClickAsync(WithShift);
        await Expect(Dialog).ToBeVisibleAsync();
        await Expect(Page.Locator("#peek-loading")).ToBeHiddenAsync();
        await Expect(Address).ToHaveTextAsync(address);
        // Its keys work once it has the focus
        await Expect(Page.Locator("#peek-frame")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Shift_and_a_click_opens_the_page_without_what_is_around_it()
    {
        await OpenAsync("/docs");
        await OpenPeekAsync(LinkTo("/docs/a.md"), "/docs/a.md");

        await Expect(Page.Locator("#peek-modal-title")).ToHaveTextAsync("a.md • docs");
        await Expect(Peek.Locator("#markdown-preview")).ToBeVisibleAsync();
        await Expect(Peek.Locator(".toolbar")).ToBeVisibleAsync();
        await Expect(Peek.Locator("#site-header")).ToBeHiddenAsync();
        await Expect(Peek.Locator("footer")).ToBeHiddenAsync();
        await Expect(Peek.Locator(".sticky-breadcrumb")).ToBeHiddenAsync();
        Assert.EndsWith("/docs", Page.Url);

        await Page.Locator("#peek-full-screen").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/docs/a.md$"));
        await Expect(Page.Locator("#site-header")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Its_toolbar_and_keys_stay_in_it()
    {
        await OpenAsync("/docs");
        await OpenPeekAsync(LinkTo("/docs/a.md"), "/docs/a.md");

        // To the editor and back, by the button and by the key
        await Peek.Locator("#edit-button").ClickAsync();
        await Expect(Address).ToHaveTextAsync("/docs/a.md?edit");
        await Peek.Locator("#preview-button").ClickAsync();
        await Expect(Address).ToHaveTextAsync(new Regex("^/docs/a.md\\??$"));
        await Expect(Peek.Locator("#markdown-preview")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("p");
        await Expect(Address).ToHaveTextAsync("/docs/a.md?preferences");

        // Also while the focus is on the frame of the dialog
        await Page.Locator("#peek-modal .btn-close").FocusAsync();
        await Page.Keyboard.PressAsync("Backspace");
        await Expect(Address).ToHaveTextAsync("/docs/a.md");
        await Page.Keyboard.PressAsync("Backspace");
        await Expect(Address).ToHaveTextAsync("/docs");
        Assert.EndsWith("/docs", Page.Url);
        await Expect(Dialog).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Escape_closes_it_only_where_it_does_nothing_in_it()
    {
        await OpenAsync("/docs");
        await OpenPeekAsync(LinkTo("/docs/a.md"), "/docs/a.md");

        await Page.Keyboard.PressAsync("Alt+t");
        await Expect(Dialog).ToBeVisibleAsync();
        await Peek.Locator("#open-tabs-button").EvaluateAsync("button => button.click()");
        await Expect(Peek.Locator("#open-tabs-modal")).ToBeVisibleAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Peek.Locator("#open-tabs-modal")).ToHaveCountAsync(0);
        await Expect(Dialog).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);
        await Expect(LinkTo("/docs/a.md")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task The_shortcuts_of_the_dialog_are_shown_with_those_of_its_page()
    {
        await OpenAsync("/docs");
        await OpenPeekAsync(LinkTo("/docs/a.md"), "/docs/a.md");
        ILocator hints = Page.Locator("body > .key-hint");

        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(Peek.Locator(".key-hint").First).ToBeVisibleAsync();
        await Expect(hints).ToHaveTextAsync(["⎋", "⇧F12"]);
        await Page.Keyboard.UpAsync("ControlRight");
        await Expect(hints).ToHaveCountAsync(0);

        // Escape leaves the editor first
        await Page.Keyboard.PressAsync("e");
        await Expect(Address).ToHaveTextAsync("/docs/a.md?edit");
        await Peek.Locator(".monaco-editor .view-lines").First.ClickAsync();
        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(hints).ToHaveTextAsync(["⇧F12"]);
        await Page.Keyboard.UpAsync("ControlRight");

        await Page.Keyboard.PressAsync("Shift+F12");
        await Expect(Page).ToHaveURLAsync(new Regex("/docs/a.md\\?edit$"));
        await Expect(Dialog).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task The_page_of_a_file_opens_the_directories_above_and_the_links_of_its_note()
    {
        _ = Tree.File("docs/nested/b.md", "# B\n\n[to a](../a.md) [here](#b)");
        await OpenAsync("/docs/nested/b.md");

        await OpenPeekAsync(Page.Locator(".breadcrumb-parent[data-address='/docs'] a"), "/docs");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);

        await OpenPeekAsync(Page.Locator("#up-button"), "/docs/nested");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);

        await OpenPeekAsync(Page.Locator("#markdown-preview a").GetByText("to a"), "/docs/a.md");
        Assert.EndsWith("/docs/nested/b.md", Page.Url);
    }

    [Fact]
    public async Task A_link_whose_address_cant_be_decoded_opens_like_any_other()
    {
        _ = Tree.File("docs/links.md", "[half](/docs/100%.md) [to a](a.md)");
        await OpenAsync("/docs/links.md");

        await Page.Locator("#markdown-preview a").GetByText("half").ClickAsync(WithShift);
        await Expect(Dialog).ToBeVisibleAsync();
        await Expect(Address).ToHaveTextAsync("/docs/100%.md");
        await Page.Locator("#peek-modal .btn-close").ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);

        await OpenPeekAsync(Page.Locator("#markdown-preview a").GetByText("to a"), "/docs/a.md");
    }

    /// <summary>In the editor of docs/a.md with auto-save off, with text typed at its start that isn't saved.</summary>
    private async Task TypeUnsavedAsync(string text)
    {
        await OpenAsync("/docs/a.md?edit&autoSave=false");
        await Page.Locator(".monaco-editor .view-lines").First.ClickAsync();
        await Page.Keyboard.PressAsync("Control+Home");
        await Page.Keyboard.TypeAsync(text);
        await Expect(Page.Locator("#save-button")).ToHaveAttributeAsync("aria-disabled", "false");
    }

    private Task<string> EditorTextAsync() => Page.EvaluateAsync<string>("() => monaco.editor.getEditors()[0].getValue()");

    [Fact]
    public async Task From_the_editor_the_note_is_shown_with_what_is_not_saved_and_typing_goes_on_where_it_was()
    {
        string saved = Tree.Read("docs/a.md");
        await TypeUnsavedAsync("Typed **just now** ");

        await OpenPeekAsync(Page.Locator("#preview-button"), "/docs/a.md");
        await Expect(Peek.Locator("#markdown-preview strong")).ToHaveTextAsync("just now");
        await Expect(Peek.Locator("#unsaved-notice")).ToBeVisibleAsync();
        // The live connection doesn't put the saved text back
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        await Expect(Peek.Locator("#markdown-preview strong")).ToHaveTextAsync("just now");

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);
        await Page.Keyboard.TypeAsync("and on ");

        Assert.StartsWith("Typed **just now** and on ", await EditorTextAsync());
        Assert.Equal(saved, Tree.Read("docs/a.md"));
    }

    [Fact]
    public async Task With_nothing_unsaved_the_note_is_shown_as_it_is()
    {
        await OpenAsync("/docs/a.md?edit&autoSave=false");
        await Expect(Page.Locator(".monaco-editor .view-lines").First).ToBeVisibleAsync();
        await OpenPeekAsync(Page.Locator("#preview-button"), "/docs/a.md");
        await Expect(Peek.Locator("#markdown-preview")).ToBeVisibleAsync();
        await Expect(Peek.Locator("#unsaved-notice")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task What_is_edited_in_the_peek_of_the_same_note_is_gone_on_with()
    {
        await TypeUnsavedAsync("First ");
        await OpenPeekAsync(Page.Locator("#preview-button"), "/docs/a.md");
        await Peek.Locator("#edit-button").ClickAsync();
        await Expect(Address).ToHaveTextAsync("/docs/a.md?edit");
        await Peek.Locator(".monaco-editor .view-lines").First.ClickAsync();
        await Page.Keyboard.PressAsync("Control+Home");
        await Page.Keyboard.TypeAsync("Second ");

        await Page.RunAndWaitForRequestAsync(() => Page.Locator("#peek-modal .btn-close").ClickAsync(),
            request => request.IsNavigationRequest && request.Frame == Page.MainFrame);

        await Expect(Page.Locator(".monaco-editor .view-lines").First).ToContainTextAsync(new Regex("Second.First"));
    }

    [Fact]
    public async Task From_the_note_its_editor_opens()
    {
        await OpenAsync("/docs/a.md");
        await OpenPeekAsync(Page.Locator("#edit-button"), "/docs/a.md?edit");
        await Expect(Peek.Locator(".monaco-editor .view-lines").First).ToBeVisibleAsync();
        Assert.EndsWith("/docs/a.md", Page.Url);
    }

    [Fact]
    public async Task Another_peek_opens_in_place_of_it()
    {
        await OpenAsync("/");
        await OpenPeekAsync(LinkTo("/docs"), "/docs");

        await Peek.Locator(".entry-row a[href='/docs/a.md']").ClickAsync(WithShift);

        await Expect(Address).ToHaveTextAsync("/docs/a.md");
        await Expect(Peek.Locator("#peek-modal")).ToHaveCountAsync(0);
        Assert.Single(Context.Pages);
    }

    [Fact]
    public async Task The_preferences_open_in_it_and_unsaved_changes_are_asked_about()
    {
        await OpenAsync("/docs/a.md");
        await OpenPeekAsync(Page.Locator("#preferences-button"), "/docs/a.md?preferences");
        await Expect(Peek.Locator(".monaco-editor").First).ToBeVisibleAsync();
        await Peek.Locator("#preferences-editor .view-lines, .preferences-editor .view-lines").First.ClickAsync();
        await Page.Keyboard.TypeAsync("x");

        List<string> asked = [];
        bool leave = false;
        Page.Dialog += async (_, dialog) =>
        {
            asked.Add(dialog.Message);
            await (leave ? dialog.AcceptAsync() : dialog.DismissAsync());
        };
        await Page.Locator("#peek-modal .btn-close").ClickAsync();
        await Expect(Dialog).ToBeVisibleAsync();
        Assert.Single(asked);

        leave = true;
        await Page.Locator("#peek-modal .btn-close").ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task Holding_a_finger_on_an_entry_opens_it_and_does_not_follow_it()
    {
        await OpenAsync("/docs");

        // (Playwright has no long tap)
        await LinkTo("/docs/a.md").EvaluateAsync("""
            async link => {
                const { x, y } = link.getBoundingClientRect();
                const touch = new Touch({ identifier: 1, target: link, clientX: x + 2, clientY: y + 2 });
                link.dispatchEvent(new TouchEvent('touchstart', { touches: [touch], changedTouches: [touch], bubbles: true, cancelable: true }));
                await new Promise(resolve => setTimeout(resolve, 600));
                const lifted = new TouchEvent('touchend', { touches: [], changedTouches: [touch], bubbles: true, cancelable: true });
                if (link.dispatchEvent(lifted))
                    link.click();
            }
            """);

        await Expect(Dialog).ToBeVisibleAsync();
        await Expect(Address).ToHaveTextAsync("/docs/a.md");
        Assert.EndsWith("/docs", Page.Url);
    }

    [Fact]
    public async Task The_page_is_shown_as_it_is_now_once_something_was_changed_in_it()
    {
        await OpenAsync("/");
        await OpenPeekAsync(LinkTo("/docs"), "/docs");
        await Peek.Locator(".entry-row[data-path='docs/a.md'] .entry-select").CheckAsync();
        await Expect(Peek.Locator(".entry-row[data-path='docs/a.md']")).ToHaveClassAsync(new Regex("table-active"));

        await Page.RunAndWaitForRequestAsync(() => Page.Locator("#peek-modal .btn-close").ClickAsync(),
            request => request.IsNavigationRequest && request.Frame == Page.MainFrame);

        // What was selected in it stays so
        await Expect(Page.Locator(".entry-row[data-path='docs'] .entry-select")).ToHaveJSPropertyAsync("indeterminate", true);
    }

    [Fact]
    public async Task The_first_button_leads_to_the_directory_above_and_is_disabled_at_the_top()
    {
        await OpenAsync("/docs/nested/b.md");
        await Expect(Page.Locator(".toolbar :is(a, button)").First).ToHaveIdAsync("up-button");
        await Page.Locator("#up-button").ClickAsync();
        await ExpectUpToLeadToAsync("/docs");
        await Page.Keyboard.PressAsync("Alt+ArrowUp");
        await ExpectUpToLeadToAsync("/");
        await Page.Keyboard.PressAsync("Backspace");
        await Expect(Page).ToHaveURLAsync(new Regex(":\\d+/$"));
        await Expect(Page.Locator("#up-button")).ToHaveAttributeAsync("aria-disabled", "true");
    }

    [Theory]
    [InlineData("perms")]
    [InlineData("config")]
    [InlineData("preferences")]
    public async Task Backspace_leads_from_the_pages_about_a_file_back_to_it(string page)
    {
        await using IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage adminPage = await admin.NewPageAsync();
        _ = await adminPage.GotoAsync($"/docs/nested/b.md?{page}");
        await Assertions.Expect(adminPage.Locator("#back-button[aria-keyshortcuts='Backspace']")).ToBeVisibleAsync();
        // (The editor takes the focus once it is there, and Backspace with it)
        await Assertions.Expect(adminPage.Locator(".monaco-editor .view-lines").First).ToBeVisibleAsync();
        await adminPage.EvaluateAsync("() => document.activeElement.blur()");

        await adminPage.Keyboard.PressAsync("Backspace");

        await Assertions.Expect(adminPage).ToHaveURLAsync(new Regex("/docs/nested/b.md$"));
    }

    [Fact]
    public async Task The_messages_of_the_page_behind_are_under_it()
    {
        await OpenAsync("/docs");
        await OpenPeekAsync(LinkTo("/docs/a.md"), "/docs/a.md");
        await Page.EvaluateAsync("() => notify('Behind', 'info', { sticky: true })");

        const string isCovered = """
            () => {
                const card = document.querySelector('#floating-cards .toast-card');
                const box = card.getBoundingClientRect();
                const top = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                return !card.contains(top);
            }
            """;
        Assert.True(await Page.EvaluateAsync<bool>(isCovered));

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);
        Assert.False(await Page.EvaluateAsync<bool>(isCovered));
    }

    [Fact]
    public async Task What_opens_it_is_said_at_the_bottom_only_while_the_shortcuts_are_shown()
    {
        await OpenAsync("/docs");
        await Expect(Page.Locator("#peek-hint")).ToBeHiddenAsync();
        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(Page.Locator("#peek-hint")).ToBeVisibleAsync();
        await Page.Keyboard.UpAsync("ControlRight");
        await Expect(Page.Locator("#peek-hint")).ToBeHiddenAsync();
    }

    /// <summary>The page with that way up is there, and so are its shortcuts (shortcuts.ts describes them once it has run).</summary>
    private async Task ExpectUpToLeadToAsync(string address)
        => await Expect(Page.Locator($"#up-button[href='{address}'][aria-keyshortcuts]")).ToBeVisibleAsync();

    [Fact]
    public async Task The_way_to_the_other_view_comes_before_saving()
    {
        await OpenAsync("/docs/a.md?edit");
        string[] ids = await Page.Locator(".toolbar-group :is(a, button)").EvaluateAllAsync<string[]>("buttons => buttons.map(button => button.id)");
        Assert.Equal(["up-button", "preview-button", "save-button", "autosave-button"], ids.Take(4));
    }

    [Fact]
    public async Task A_reference_that_is_not_saved_has_its_card_in_it_and_escape_closes_the_card_first()
    {
        Tree.File("docs/john.md", "# John\n\nGardener");
        await TypeUnsavedAsync("Ask ./john.md now ");
        await OpenPeekAsync(Page.Locator("#preview-button"), "/docs/a.md");
        ILocator card = Peek.Locator("#reference-card");

        await Peek.Locator("a.reference").HoverAsync();
        await Expect(card).ToContainTextAsync("Gardener");
        // Inside the frame, which is smaller than the page
        LocatorBoundingBoxResult box = (await card.BoundingBoxAsync())!, frame = (await Page.Locator("#peek-frame").BoundingBoxAsync())!;
        Assert.True(box.X >= frame.X && box.Y >= frame.Y && box.X + box.Width <= frame.X + frame.Width && box.Y + box.Height <= frame.Y + frame.Height);

        await Page.Keyboard.PressAsync("Escape");
        await Expect(card).ToHaveCountAsync(0);
        await Expect(Dialog).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);
    }
}
