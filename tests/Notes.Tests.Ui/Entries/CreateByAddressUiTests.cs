using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Entries;

/// <summary>An address that has something created once it is opened (docs/development/url-parameters.md, Creating by an address).</summary>
public sealed class CreateByAddressUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    // As new entries are named, with the number of one whose name was taken
    private const string NewName = @"\d{4}-\d\d-\d\d_\d\d-\d\d(_\d+)?";

    private string[] EntriesOf(string directory)
        => [.. Directory.EnumerateFileSystemEntries(Tree.Physical(directory)).Select(entry => Path.GetFileName(entry)!)
            .Where(name => name is not (".config.json" or ".perms.json"))];

    [Fact]
    public async Task A_new_file_is_made_and_opened_rendered()
    {
        await OpenAsync("/docs/nested?new-file");

        await Expect(Page).ToHaveURLAsync(new Regex($@"/docs/nested/{NewName}\.md$"));
        await Expect(Page.Locator("#markdown-preview")).ToHaveCountAsync(1);
        Assert.Equal(2, EntriesOf("docs/nested").Length);
    }

    [Fact]
    public async Task A_directory_a_file_in_it_and_its_editor_can_be_chained()
    {
        await OpenAsync("/docs/nested?new-directory&new-file&edit");

        await Expect(Page).ToHaveURLAsync(new Regex($@"/docs/nested/{NewName}/{NewName}\.md\?edit$"));
        await WaitForEditorAsync();
        string directory = Assert.Single(EntriesOf("docs/nested"), name => name != "b.md");
        Assert.Single(EntriesOf("docs/nested/" + directory));
    }

    [Fact]
    public async Task Going_back_and_loading_again_create_nothing_more()
    {
        await OpenAsync("/team");
        await Page.EvaluateAsync("() => { location.href = '/docs/nested?new-directory'; }");
        await Expect(Page).ToHaveURLAsync(new Regex($@"/docs/nested/{NewName}$"));

        _ = await Page.ReloadAsync();
        _ = await Page.GoBackAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/team$"));
        Assert.Equal(2, EntriesOf("docs/nested").Length);
    }

    [Fact]
    public async Task A_redirect_can_lead_to_it()
    {
        Tree.Config("docs", $$"""
            { "version": "{{Cfg.Version}}", "gitignore": false,
              "options": { "redirects": { "today": "/docs/nested?new-directory&new-file&edit" } }, "files": [] }
            """);

        await OpenAsync("/docs/today");

        await Expect(Page).ToHaveURLAsync(new Regex($@"/docs/nested/{NewName}/{NewName}\.md\?edit$"));
    }

    [Fact]
    public async Task Where_nothing_may_be_created_it_says_so_and_stops()
    {
        await OpenAsync("/shelf?new-directory&new-file&edit");

        await Expect(ToastOf("danger")).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/shelf\?edit$"));
        Assert.Equal(["item.md"], EntriesOf("shelf"));
    }

    [Fact]
    public async Task Without_an_account_nothing_is_created_and_logging_in_keeps_the_address()
    {
        await using IBrowserContext anonymous = await NewContextAsync(Users.Anonymous);
        IPage page = await anonymous.NewPageAsync();

        _ = await page.GotoAsync("/docs/nested?new-file");

        await Assertions.Expect(page.Locator(".toast-card[data-kind='danger']")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#login-notice a").First).ToHaveAttributeAsync("href", new Regex("new-file"));
        Assert.Equal(["b.md"], EntriesOf("docs/nested"));
    }
}
