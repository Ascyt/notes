using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.ZippedFolders;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Tests.Ui.ZippedFolders;

/// <summary>
/// Archived directories that need attention, in the browser: the message on their page with its buttons (_FolderProblems), the mark in the listing,
/// the list at the hard drive button, and the toast. Each test has a folder of its own and solves what it made, as the list has all of them.
/// </summary>
public sealed class FolderProblemUiTests(NoWaitForUnzippingFixture fixture) : UiTest(fixture), IClassFixture<NoWaitForUnzippingFixture>
{
    private ArchivingSwitch ArchivingSwitch => App.Services.GetRequiredService<ArchivingSwitch>();
    private FolderProblemFinder FolderProblemFinder => App.Services.GetRequiredService<FolderProblemFinder>();
    private FolderUnzipper FolderUnzipper => App.Services.GetRequiredService<FolderUnzipper>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();

    private async Task<string> ZippedFolderAsync(string name)
    {
        Tree.File($"docs/{name}/note.md", "inside");
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        Tree.Config($"docs/{name}", config.ToJsonString());
        string folder = Tree.Physical($"docs/{name}");
        await ArchivingSwitch.ConvertAsync(folder);
        Assert.True(await FolderZipper.ZipAsync(folder));
        return folder;
    }

    private async Task<IPage> AdminPageAsync(string address)
    {
        IBrowserContext context = await NewContextAsync(Users.Admin);
        IPage admin = await context.NewPageAsync();
        _ = await admin.GotoAsync(address);
        return admin;
    }

    /// <summary>For looking at it, if NOTES_SCREENSHOTS names a directory.</summary>
    private static async Task ShotAsync(IPage page, string name)
    {
        if (Environment.GetEnvironmentVariable("NOTES_SCREENSHOTS") is { Length: > 0 } directory)
            _ = await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, name + ".png") });
    }

    [Fact]
    public async Task Files_next_to_an_archive_are_told_everywhere_and_put_into_the_directory_by_an_admin()
    {
        string folder = await ZippedFolderAsync("beside-ui");
        Tree.File("docs/beside-ui/note.md", "inside");
        Tree.File("docs/beside-ui/other.md", "only here");
        IPage admin = await AdminPageAsync("/docs");
        await Expect(admin.Locator("#operations-button")).ToBeHiddenAsync();

        FolderProblemFinder.LookForProblemsEverywhere();

        // Found while the page is open: a toast with a link, and the button with its mark
        ILocator toast = admin.Locator(".toast-card").Filter(new() { HasText = "/docs/beside-ui needs attention" });
        await Expect(toast).ToHaveCountAsync(1);
        await Expect(toast.Locator("a")).ToHaveAttributeAsync("href", "/docs/beside-ui");
        await Expect(admin.Locator("#operations-button [data-problems-mark]")).ToBeVisibleAsync();
        await admin.Locator("#operations-button").ClickAsync();
        ILocator listed = admin.Locator("#problems-list li").Filter(new() { HasText = "/docs/beside-ui" });
        await Expect(listed).ToContainTextAsync("There are files next to its archive");
        await ShotAsync(admin, "problem-list");
        _ = await admin.ReloadAsync();
        await Expect(admin.Locator(".entry-row[data-path='docs/beside-ui'] [data-problem-mark]")).ToHaveCountAsync(1);
        await ShotAsync(admin, "problem-listing");

        _ = await admin.GotoAsync("/docs/beside-ui");
        ILocator problem = admin.Locator("[data-problem='FilesNextToArchive']");
        await Expect(problem).ToBeVisibleAsync();
        await Expect(admin.Locator(".entry-row[data-path='docs/beside-ui/note.md']")).ToBeVisibleAsync();
        await Expect(problem.Locator("[data-entry='note.md'] [data-same-contents]")).ToBeVisibleAsync();
        await Expect(problem.Locator("[data-entry='other.md'] [data-same-contents]")).ToBeHiddenAsync();
        await ShotAsync(admin, "problem-page");

        await problem.Locator("[data-solution='putIn']").ClickAsync();

        // (The history commits what is pending first, which waits for those of the tests that run beside this one)
        await Expect(admin.Locator(".entry-row[data-path='docs/beside-ui/other.md']")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(problem).ToHaveCountAsync(0);
        await Expect(admin.Locator("#operations-button")).ToBeHiddenAsync();
        Assert.False(File.Exists(Path.Combine(folder, "other.md")));
    }

    [Fact]
    public async Task Deleting_them_asks_first()
    {
        string folder = await ZippedFolderAsync("beside-delete-ui");
        Tree.File("docs/beside-delete-ui/other.md", "only here");
        IPage admin = await AdminPageAsync("/docs/beside-delete-ui");
        ILocator delete = admin.Locator("[data-solution='deleteFiles']");
        List<string> questions = [];
        bool accept = false;
        admin.Dialog += (_, dialog) =>
        {
            questions.Add(dialog.Message);
            _ = accept ? dialog.AcceptAsync() : dialog.DismissAsync();
        };

        await delete.ClickAsync();
        await Eventually(() => questions.Count == 1, "it asks");
        Assert.Contains("can't be undone", questions[0]);
        Assert.True(File.Exists(Path.Combine(folder, "other.md")));

        accept = true;
        await delete.ClickAsync();
        await Expect(admin.Locator("[data-problem]")).ToHaveCountAsync(0);
        Assert.False(File.Exists(Path.Combine(folder, "other.md")));
    }

    [Fact]
    public async Task A_damaged_archive_shows_only_what_is_wrong_and_the_directory_once_it_was_put_back()
    {
        string folder = await ZippedFolderAsync("damaged-ui");
        string archive = Path.Combine(folder, "_.7z");
        byte[] good = await File.ReadAllBytesAsync(archive, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(archive, [1, 2, 3], TestContext.Current.CancellationToken);

        // (The page of the unzipping goes on to what is wrong by itself)
        await OpenAsync("/docs/damaged-ui");
        await Expect(Page.Locator("[data-problem='UnreadableArchive']")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-solution]")).ToHaveCountAsync(0);
        await ShotAsync(Page, "problem-closed-reader");

        IPage admin = await AdminPageAsync("/docs/damaged-ui");
        await Expect(admin.Locator("[data-solution='tryToOpen']")).ToBeVisibleAsync();
        await ShotAsync(admin, "problem-closed-admin");
        await File.WriteAllBytesAsync(archive, good, TestContext.Current.CancellationToken);
        await admin.Locator("[data-solution='tryToOpen']").ClickAsync();

        await Expect(admin.Locator(".entry-row[data-path='docs/damaged-ui/note.md']")).ToBeVisibleAsync();
        await Expect(admin.Locator("[data-problem]")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task A_changed_archive_lets_an_admin_choose_which_one_counts()
    {
        string folder = await ZippedFolderAsync("changed-ui");
        string other = await ZippedFolderAsync("changed-other-ui");
        _ = await FolderUnzipper.Unzip(folder).Finished;
        File.Copy(Path.Combine(other, "_.7z"), Path.Combine(folder, "_.7z"), overwrite: true);
        File.SetLastWriteTimeUtc(Path.Combine(folder, "_.7z"), DateTime.UtcNow.AddDays(-3));

        IPage admin = await AdminPageAsync("/docs/changed-ui");
        await Expect(admin.Locator("[data-problem='ArchiveChanged']")).ToBeVisibleAsync();
        await ShotAsync(admin, "problem-changed");
        admin.Dialog += (_, dialog) => _ = dialog.AcceptAsync();
        await admin.Locator("[data-solution='keepCopy']").ClickAsync();

        await Expect(admin.Locator("[data-problem]")).ToHaveCountAsync(0);
        Assert.True(await FolderZipper.ZipAsync(folder));
        await Expect(admin.Locator(".toast-card").Filter(new() { HasTextRegex = new Regex("didn't work") })).ToHaveCountAsync(0);
    }
}
