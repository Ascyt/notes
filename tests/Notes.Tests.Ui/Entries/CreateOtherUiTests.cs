using Microsoft.Playwright;

namespace Notes.Tests.Ui.Entries;

/// <summary>"Create other..." below the listing (_CreateOtherModal.cshtml), all of it by keyboard.</summary>
public sealed class CreateOtherUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Dialog => Page.Locator("#create-other-modal");
    private ILocator Problem => Dialog.Locator("[data-problem]");
    private ILocator Target => Dialog.Locator("#create-redirect-to");
    private ILocator OnlyForMe => Dialog.Locator("#create-redirect-only-for-me");
    private ILocator FieldsFrom => Dialog.Locator("#create-list-fields-from");

    /// <summary>What Alice may do with the configuration of /docs.</summary>
    private void Permit() => Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));

    /// <summary>Opens the dialog and chooses with the key.</summary>
    private async Task ChooseAsync(string key)
    {
        await Page.Keyboard.PressAsync("Alt+n");
        await Expect(Dialog.Locator("[data-choose=redirect]")).ToBeVisibleAsync();
        // (The keys are the dialog's once it is shown)
        await Expect(Dialog).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bshow\b"));
        await Page.Keyboard.PressAsync(key);
    }

    [Fact]
    public async Task A_redirect_is_created_without_the_mouse_and_what_is_wrong_is_said_in_the_dialog()
    {
        Permit();
        await OpenAsync("/docs");
        int requests = 0;
        Page.Request += (_, request) => requests += request.Url.Contains("fragment=create-other") ? 1 : 0;

        await ChooseAsync("r");
        await Expect(Target).ToBeFocusedAsync();
        await Page.Keyboard.TypeAsync("nested");
        await Page.Keyboard.PressAsync("Tab");
        await Page.Keyboard.TypeAsync("a.md");
        await Expect(OnlyForMe).Not.ToBeCheckedAsync();
        await Page.Keyboard.PressAsync("Enter");
        // The name of an entry
        await Expect(Problem).ToBeVisibleAsync();
        await Expect(Dialog).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Control+a");
        await Page.Keyboard.TypeAsync("inner");
        await Page.Keyboard.PressAsync("Enter");

        await Expect(ToastOf("success")).ToBeVisibleAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        await Expect(Page.Locator("#redirects-group a")).ToHaveTextAsync("inner");
        Assert.Contains("\"inner\": { \"to\": \"nested\", \"listed\": true }", Tree.ReadConfig("docs"));
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task Going_back_keeps_what_was_typed_and_escape_closes_the_dialog()
    {
        Permit();
        await OpenAsync("/docs");
        await ChooseAsync("r");
        await Page.Keyboard.TypeAsync("nested");

        await Page.Keyboard.PressAsync("Alt+b");
        await Expect(Target).ToBeHiddenAsync();
        await Expect(Dialog.Locator("[data-choose=redirect]")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("l");
        await Expect(FieldsFrom).ToBeFocusedAsync();
        await Expect(FieldsFrom).ToHaveValueAsync("");
        await Page.Keyboard.PressAsync("Alt+b");
        await Page.Keyboard.PressAsync("r");
        await Expect(Target).ToHaveValueAsync("nested");

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog).ToHaveCountAsync(0);
        await Expect(Page.Locator("#create-other-button")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Without_the_permission_a_redirect_is_only_for_the_user_and_there_is_no_list()
    {
        // (Alice may create in /docs, but not change its configuration)
        await OpenAsync("/docs");
        await ChooseAsync("l");
        await ExpectDisabledWithReason(Dialog.Locator("[data-choose=list]"));
        await Expect(FieldsFrom).ToBeHiddenAsync();

        await Page.Keyboard.PressAsync("r");
        await Expect(OnlyForMe).ToBeCheckedAsync();
        await Expect(OnlyForMe).ToBeDisabledAsync();
        await Expect(Dialog.Locator("#create-redirect-only-for-me-reason")).ToBeVisibleAsync();
        await Page.Keyboard.TypeAsync("https://example.com/");
        await Page.Keyboard.PressAsync("Tab");
        await Page.Keyboard.TypeAsync("example");
        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.Locator("#redirects-group a")).ToHaveTextAsync("example");
        Assert.DoesNotContain("example", Tree.ReadConfig("docs") ?? "");
    }

    [Fact]
    public async Task In_a_list_enter_makes_a_list_with_the_same_fields_and_goes_there()
    {
        _ = Tree.File("docs/people/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\""));
        await OpenAsync("/docs/people");

        await ChooseAsync("l");
        await Expect(FieldsFrom).ToHaveValueAsync("..");
        // (Without the permission, no other fields can be chosen)
        await Expect(FieldsFrom).Not.ToBeEditableAsync();
        await Page.Keyboard.PressAsync("Enter");

        await Page.WaitForURLAsync(url => new Uri(url).AbsolutePath.StartsWith("/docs/people/", StringComparison.Ordinal));
        Assert.Contains("\"fieldsFrom\": \"..\"", Tree.Read(new Uri(Page.Url).AbsolutePath[1..] + "/" + ListDefinitions.FileName));
    }

    [Fact]
    public async Task Without_a_path_the_definition_of_the_new_directory_opens()
    {
        Permit();
        await OpenAsync("/docs");

        await ChooseAsync("l");
        await Page.Keyboard.PressAsync("Enter");

        await Page.WaitForURLAsync(url => url.EndsWith("?listdef", StringComparison.Ordinal));
        await Expect(Page.Locator(".monaco-editor .view-lines").First).ToBeVisibleAsync();
    }
}
