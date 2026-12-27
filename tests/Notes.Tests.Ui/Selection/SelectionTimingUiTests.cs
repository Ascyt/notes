using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.Components.Selection;
using Notes.Features.Helpers;
using Notes.Features.Operations;

namespace Notes.Tests.Ui.Selection;

/// <summary>
/// What the pages do when time runs out or something runs long: a selection the server forgot, and a transfer running in another tab. Each
/// test has an app of its own, as the clock only moves forward. Skip them with <c>--filter-not-trait "Category=Timing"</c>.
/// </summary>
[Trait("Category", "Timing")]
public sealed class SelectionTimingUiTests(SelectionTimingUiTests.Fixture fixture) : UiTest(fixture), IClassFixture<SelectionTimingUiTests.Fixture>
{
    /// <summary>An app of its own, so that moving the clock affects no other test class.</summary>
    public new sealed class Fixture : UiFixture;

    private ILocator Bar => Page.Locator("#selection-bar");

    private IReadOnlyList<string> ServerSelection => App.Services.GetRequiredService<ISelectionService>().Get(Users.Alice.Sub!).Paths;

    private async Task SelectAsync(string directory, string path)
    {
        await OpenAsync("/" + directory);
        await Page.Locator($"tr.entry-row[data-path='{path}'] .entry-select").CheckAsync();
        await Eventually(() => ServerSelection.Contains(path), "the server has the selection");
    }

    private async Task MoveClockUntilAsync(ILocator element, string attribute, string value)
    {
        await MoveClockUntilAsync(async () => await element.GetAttributeAsync(attribute) == value);
        await Expect(element).ToHaveAttributeAsync(attribute, value);
    }

    /// <summary>
    /// The page only takes an answer about the selection that is newer than what it shows. A selection that was forgotten (or one from before
    /// the server restarted) must therefore look older than the new one, or the page would show the old selection until it is reloaded.
    /// </summary>
    [Fact]
    public async Task A_page_whose_selection_the_server_forgot_says_so_and_shows_the_selection_as_it_is()
    {
        await SelectAsync("docs", "docs/a.md");
        await OpenAsync("/team");
        await Expect(Bar).ToBeVisibleAsync();

        App.Time.Advance(TimeSpan.FromMinutes(31));
        await Page.Locator("#selection-copy").ClickAsync();

        await Expect(ToastOf("danger")).ToBeVisibleAsync();
        await Expect(Bar).ToBeHiddenAsync();
        Assert.False(Tree.Exists("team/a.md"));
    }

    [Fact]
    public async Task Another_tab_waits_for_a_running_transfer_and_then_shows_the_result()
    {
        await SelectAsync("docs", "docs/a.md");
        await OpenAsync("/team");
        IPage other = await Context.NewPageAsync();
        // (It would go on without the page after a second, and let go of the selection)
        OngoingWork ongoing = App.Services.GetRequiredService<OngoingWork>();
        TimeSpan answersAfter = ongoing.AnswersAfter;
        ongoing.AnswersAfter = TimeSpan.FromMinutes(5);

        Task copied;
        // (In a flow of its own, as another operation would hold it)
        using (await Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(App.NotesDir)))
        {
            await Page.Locator("#selection-copy").ClickAsync();
            // What covers the tab says that it waits, with the hourglass
            await MoveClockUntilAsync(async () => await Page.Locator("#busy-overlay .pending-mark").IsVisibleAsync());
            await Expect(Page.Locator("#busy-overlay .pending-mark")).ToBeVisibleAsync();
            await Eventually(() => App.Services.GetRequiredService<ISelectionService>().Get(Users.Alice.Sub!).Busy, "the transfer has started");

            // As if it had copied half of it, for the other tab (told every second by the app's clock, which only the test moves)
            WorkProgress half = new(WorkSteps.Copying);
            half.Begin(WorkPhases.CopyingEntries, files: 2);
            half.Add(files: 1);
            App.Services.GetRequiredService<ISelectionService>().ShowProgress(Users.Alice.Sub!, half);

            // The other tab sees that the selection is busy: no actions, the progress, the boxes disabled
            _ = await other.GotoAsync("/docs");
            await MoveClockUntilAsync(other.Locator("#selection-progress"), "aria-valuenow", "50");
            await Assertions.Expect(other.Locator("#selection-spinner")).ToBeHiddenAsync();
            await Assertions.Expect(other.Locator("#selection-actions")).ToBeHiddenAsync();
            await Assertions.Expect(other.Locator("tr.entry-row[data-path='docs/a.md'] .entry-select")).ToBeDisabledAsync();
            // (The copy waits for the first commit of the new app's history, which can take longer than usual while other tests run)
            copied = Expect(ToastOf("success")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        }

        await copied;
        // ...and when it is done, it reloads (the selection is gone) by itself
        await Assertions.Expect(other.Locator("#selection-bar")).ToBeHiddenAsync(new() { Timeout = 10_000 });
        await Assertions.Expect(other.Locator("tr.entry-row[data-path='docs/a.md'] .entry-select")).ToBeEnabledAsync();
        Assert.True(Tree.Exists("team/a.md"));
        ongoing.AnswersAfter = answersAfter;
    }
}
