using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Ui.Operations;

/// <summary>
/// The button of the toolbar for the storage operations that run, its dialog (_Operations), and the hourglass of what is pending. Each test has
/// a folder of its own, as the app keeps which ones are unzipped across the tests.
/// </summary>
public sealed class OperationsUiTests(NoWaitForUnzippingFixture fixture) : UiTest(fixture), IClassFixture<NoWaitForUnzippingFixture>
{
    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private ArchivingSwitch ArchivingSwitch => App.Services.GetRequiredService<ArchivingSwitch>();
    private FolderUses FolderUses => App.Services.GetRequiredService<FolderUses>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private ILocator Button => Page.Locator("#operations-button");

    /// <summary>docs/&lt;name&gt; with note.md, archived (and unzipped).</summary>
    private async Task<string> ArchivedFolderAsync(string name)
    {
        Tree.File($"docs/{name}/note.md", "inside");
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        Tree.Config($"docs/{name}", config.ToJsonString());
        string folder = Tree.Physical($"docs/{name}");
        await ArchivingSwitch.ConvertAsync(folder);
        return folder;
    }

    [Fact]
    public async Task A_running_zipping_shows_the_button_and_its_row_in_the_dialog_where_it_can_be_cancelled()
    {
        string folder = await ArchivedFolderAsync("ops-ui");
        FolderArchiver archiver = App.Services.GetRequiredService<FolderArchiver>();
        using ManualResetEventSlim reached = new();
        using ManualResetEventSlim release = new();
        archiver.StepReached = step =>
        {
            if (step != ArchiveStep.ArchiveWritten)
                return;
            reached.Set();
            _ = release.Wait(TimeSpan.FromSeconds(30));
        };
        try
        {
            await OpenAsync("/docs");
            await Expect(Button).ToBeHiddenAsync();
            // Started by alice, from the page (as the zip button does)
            _ = await Page.EvaluateAsync("""
                () => fetch('/docs/ops-ui?zip=entry', { method: 'POST',
                    headers: { 'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]').value } })
                """);
            Assert.True(reached.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

            await Expect(Button).ToBeVisibleAsync();
            await Expect(Button).ToHaveClassAsync(new Regex("btn-outline-secondary"));
            await Button.ClickAsync();
            ILocator row = Page.Locator("#operations-list li");
            await Expect(row).ToHaveCountAsync(1);
            await Expect(row.Locator(".operation-title")).ToHaveTextAsync("Zipping an archived directory");
            await Expect(row.Locator(".operation-directory")).ToHaveAttributeAsync("href", "/docs/ops-ui");
            await Expect(row.Locator(".operation-user")).ToContainTextAsync("alice");
            // (What it is doing is told with its progress, every second by the app's clock)
            string writing = new Notes.Features.Components.Busy.ProgressTexts().Writing;
            await MoveClockUntilAsync(async () => (await row.Locator(".operation-detail").TextContentAsync() ?? "").Contains(writing));
            await Expect(row.Locator(".operation-detail")).ToContainTextAsync(writing);
            await Expect(row.Locator(".progress")).ToBeVisibleAsync();

            await row.Locator(".operation-cancel").ClickAsync();
            // (Let go of once the server was told: otherwise it may simply finish first)
            await Eventually(() => App.Services.GetRequiredService<Notes.Features.Operations.StorageOperations>().Running.All(running => running.IsCancelled),
                "it was told to stop");
            release.Set();

            await Expect(row).ToHaveCountAsync(0);
            await Expect(Page.Locator("#operations-nothing")).ToBeVisibleAsync();
            Assert.NotNull(Archives.MountedAt(folder));
        }
        finally
        {
            release.Set();
            archiver.StepReached = null;
        }
    }

    [Fact]
    public async Task A_zipping_that_waits_has_an_hourglass_in_place_of_its_bar()
    {
        string folder = await ArchivedFolderAsync("ops-pending-ui");
        // Something uses it: the zipping waits for that (a while at most)
        IDisposable use = await FolderUses.UseAsync(folder);
        Task<bool> zipping = Task.Run(() => FolderZipper.ZipAsync(folder));
        try
        {
            await Eventually(() => Archives.ZipStatusOf(folder) is not null, "it waits to be zipped");
            await OpenAsync("/docs");

            ILocator mark = Page.Locator(".entry-row[data-path='docs/ops-pending-ui'] [data-archived-mark='zipping']");
            await Expect(mark.Locator(".pending-mark")).ToBeVisibleAsync();
            await Expect(mark.Locator(".pending-mark")).ToHaveAttributeAsync("title", new Regex("^Waiting until nothing uses"));
            await Expect(mark.Locator(".progress")).ToBeHiddenAsync();

            await Button.ClickAsync();
            await Expect(Page.Locator("#operations-list li .pending-mark")).ToBeVisibleAsync();
        }
        finally
        {
            // (Waited for in any case: one still running would be in the way of the next test)
            use.Dispose();
            _ = await zipping;
        }
    }

    [Fact]
    public async Task A_part_is_under_its_operation_without_a_cancel_and_one_that_failed_leads_to_where_it_is()
    {
        Tree.File("docs/ops-parts-ui/note.md", "inside");
        StorageOperations operations = App.Services.GetRequiredService<StorageOperations>();
        await OpenAsync("/docs");
        ILocator toasts = Page.Locator("#floating-cards .toast-card");

        string folder = Tree.Physical("docs/ops-parts-ui");
        // (Once the button shows, the page is connected, and is told what begins)
        using RunningOperation copying = operations.Begin(OperationKind.Copying, folder, new WorkProgress(WorkSteps.Copying), announced: false);
        await Expect(Button).ToBeVisibleAsync();
        using RunningOperation moving = operations.Begin(OperationKind.Moving, folder, new WorkProgress(WorkSteps.MovingWithinLocation));
        using (operations.Begin(OperationKind.Zipping, folder, new WorkProgress(WorkSteps.Zipping), context: OperationContext.For(moving.Operation)))
        {
            await Button.ClickAsync();
            ILocator rows = Page.Locator("#operations-list li");
            await Expect(rows).ToHaveCountAsync(3);
            ILocator part = Page.Locator($"#operations-list li[data-operation='{moving.Operation.Id}'] + li[data-part-of='{moving.Operation.Id}']");
            await Expect(part.Locator(".operation-title")).ToHaveTextAsync("Zipping an archived directory");
            await Expect(part.Locator(".operation-cancel")).ToHaveCountAsync(0);
            await Expect(toasts).ToHaveCountAsync(1);
        }

        moving.EndAs(new OperationEnd(OperationOutcome.Failed, OperationReason.InUse));
        moving.Dispose();
        ILocator failed = toasts.Filter(new LocatorFilterOptions { HasText = "Moving into /docs/ops-parts-ui: failed, as something in it is in use" });
        await Expect(failed.Locator("a")).ToHaveAttributeAsync("href", "/docs/ops-parts-ui");
    }

    [Fact]
    public async Task What_covers_the_page_while_a_move_waits_says_so_and_can_cancel_it()
    {
        Tree.File("docs/ops-cover-ui.md", "mine");
        await OpenAsync("/docs");
        await Page.Locator("tr.entry-row[data-path='docs/ops-cover-ui.md'] .entry-select").CheckAsync();
        await Expect(Page.Locator("#selection-count")).ToHaveAttributeAsync("data-count", "1");
        await OpenAsync("/team");
        ILocator cover = Page.Locator("#busy-overlay");
        // (It would go on without the page after a second)
        OngoingWork ongoing = App.Services.GetRequiredService<OngoingWork>();
        TimeSpan answersAfter = ongoing.AnswersAfter;
        ongoing.AnswersAfter = TimeSpan.FromMinutes(5);

        // (In a flow of its own, as another operation would hold it)
        using (await Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(App.NotesDir)))
        {
            await Page.Locator("#selection-move").ClickAsync();
            await Expect(cover.Locator("#busy-overlay-message")).ToHaveTextAsync(new Regex("^Moving"));
            await MoveClockUntilAsync(async () => await cover.Locator(".pending-mark").IsVisibleAsync());
            await Expect(cover.Locator(".pending-mark")).ToBeVisibleAsync();
            await Expect(cover.Locator("#busy-overlay-progress")).ToBeHiddenAsync();
            await Expect(cover.Locator("#busy-overlay-part")).ToBeHiddenAsync();

            // By the keyboard: Tab gets to nothing but Cancel
            await Page.Keyboard.PressAsync("Tab");
            await Expect(cover.Locator("#busy-overlay-cancel")).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("Enter");

            // While the other operation still holds it
            await Expect(cover).ToBeHiddenAsync();
            await Expect(Page.Locator("#floating-cards .toast-card").Filter(new() { HasText = "cancelled" }).First).ToBeVisibleAsync();
        }
        Assert.True(Tree.Exists("docs/ops-cover-ui.md"));
        Assert.False(Tree.Exists("team/ops-cover-ui.md"));
        ongoing.AnswersAfter = answersAfter;
        // The page can be used again, and has the selection as it was
        await Expect(Page.Locator("#selection-actions")).ToBeVisibleAsync();
        await Page.Locator("#selection-clear").ClickAsync();
    }

    [Fact]
    public async Task What_is_zipped_for_a_move_is_shown_under_it_and_its_cancel_is_disabled_once_it_finishes()
    {
        await OpenAsync("/docs");
        StorageOperations operations = App.Services.GetRequiredService<StorageOperations>();
        using WorkProgress work = new(WorkSteps.MovingWithinLocation);
        work.Begin(WorkPhases.ZippingInside);
        using RunningOperation moving = operations.Begin(OperationKind.Moving, Tree.Physical("docs"), work, Users.Alice.ToPrincipal(), announced: false);
        using WorkProgress zipping = new(WorkSteps.Zipping);
        zipping.Begin(WorkPhases.Checking, files: 4);
        zipping.Add(files: 1);
        RunningOperation part = operations.Begin(OperationKind.Zipping, Tree.Physical("docs"), zipping,
            context: OperationContext.For(moving.Operation), announced: false);
        // As a move of the page does it, until the test lets it go
        _ = await Page.EvaluateAsync("""
            id => { whileBusy(cover => { cover.follow(id); return new Promise(resolve => window.endMove = resolve); },
                { blockPage: true, message: 'Moving' }); }
            """, moving.Operation.Id.ToString());
        ILocator cover = Page.Locator("#busy-overlay");

        // The step it is at can't be counted: a spinner. The part has a bar of its own.
        await Expect(cover.Locator("#busy-overlay-detail")).ToHaveTextAsync("Step 2 of 3: Zipping the archived directories in it");
        await Expect(cover.Locator("#busy-overlay-work .working-mark")).ToBeVisibleAsync();
        await Expect(cover.Locator("#busy-overlay-part-progress")).ToHaveAttributeAsync("aria-valuenow", "25");
        await Expect(cover.Locator("#busy-overlay-part-detail")).ToHaveTextAsync("Step 3 of 5: Checking the new archive: 1 of 4 files (25%)");
        await Expect(cover.Locator("#busy-overlay-cancel")).ToBeEnabledAsync();

        part.Dispose();
        work.Finish();
        work.Begin(WorkPhases.MovingEntries);
        await MoveClockUntilAsync(async () => await cover.Locator("#busy-overlay-cancel").IsDisabledAsync());
        await Expect(cover.Locator("#busy-overlay-cancel")).ToHaveAttributeAsync("title", new OperationTexts().IsFinishing);
        await Expect(cover.Locator("#busy-overlay-part")).ToBeHiddenAsync();

        _ = await Page.EvaluateAsync("() => window.endMove()");
        await Expect(cover).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Who_isnt_logged_in_has_no_button()
    {
        IBrowserContext anonymous = await NewContextAsync(Users.Anonymous);
        IPage page = await anonymous.NewPageAsync();
        _ = await page.GotoAsync("/");

        await Assertions.Expect(page.Locator("#operations-button")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#operations-modal")).ToHaveCountAsync(0);
        await anonymous.DisposeAsync();
    }
}
