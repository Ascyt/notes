using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.Components.Transfer;
using Notes.Features.Operations;
using static Microsoft.Playwright.Assertions;

namespace Notes.Tests.Ui.Operations;

/// <summary>
/// Copies that go on after the page has its answer (docs/development/storage-operations.md, Where it is shown): the page can be used meanwhile,
/// the listings mark what is worked on, and are loaded again once it is done.
/// </summary>
public sealed class OngoingWorkUiTests : UiTest, IClassFixture<UiFixture>, IDisposable
{
    private readonly ManualResetEventSlim _release = new();

    public OngoingWorkUiTests(UiFixture fixture) : base(fixture)
    {
        App.Services.GetRequiredService<OngoingWork>().AnswersAfter = TimeSpan.Zero;
        App.Services.GetRequiredService<TransferExecutor>().StepReached = step =>
        {
            if (step == TransferStep.Copied)
                _ = _release.Wait(TimeSpan.FromSeconds(60));
        };
    }

    public void Dispose()
    {
        _release.Set();
        App.Services.GetRequiredService<TransferExecutor>().StepReached = null;
    }

    private ILocator Cover => Page.Locator("#busy-overlay");
    private ILocator Arriving => Page.Locator("[data-arriving]");
    private static ILocator RowOf(IPage page, string path) => page.Locator($"tr.entry-row[data-path='{path}']");

    /// <summary>Selects the directory in docs and starts copying it into the team's, whose page is open then.</summary>
    private async Task StartCopyAsync(string name)
    {
        Tree.File($"docs/{name}/inside.md", "inside");
        await OpenAsync("/docs");
        await RowOf(Page, "docs/" + name).Locator(".entry-select").CheckAsync();
        await Expect(Page.Locator("#selection-count")).ToHaveAttributeAsync("data-count", "1");
        await OpenAsync("/team");
        await Page.Locator("#selection-copy").ClickAsync();
        await Expect(Arriving).ToHaveAttributeAsync("data-arriving", "team/" + name);
        await Expect(Cover).ToBeHiddenAsync();
    }

    [Fact]
    public async Task The_page_can_be_used_while_a_copy_goes_on_and_shows_it_once_it_is_there_with_the_selection_kept()
    {
        await StartCopyAsync("ongoing-ui");
        // (Its bar is there only while the step can be counted)
        await Expect(Arriving.Locator(".entry-in-work")).ToBeVisibleAsync();
        await Expect(RowOf(Page, "team/ongoing-ui")).ToHaveCountAsync(0);

        // Something else is selected meanwhile
        await RowOf(Page, "team/plan.md").Locator(".entry-select").CheckAsync();
        await Expect(Page.Locator("#selection-count")).ToHaveAttributeAsync("data-count", "1");

        // Where it comes from, its row has the bar
        IPage source = await Context.NewPageAsync();
        _ = await source.GotoAsync("/docs");
        await Expect(RowOf(source, "docs/ongoing-ui").Locator(".entry-in-work")).ToBeVisibleAsync();
        await Expect(source.Locator(".entry-in-work")).ToHaveCountAsync(1);

        _release.Set();

        await Expect(RowOf(Page, "team/ongoing-ui")).ToBeVisibleAsync();
        await Expect(Arriving).ToHaveCountAsync(0);
        await Expect(Page.Locator("#floating-cards .toast-card")).ToHaveCountAsync(1);
        await Expect(RowOf(Page, "team/plan.md").Locator(".entry-select")).ToBeCheckedAsync();
        await Expect(source.Locator(".entry-in-work")).ToHaveCountAsync(0);
        await Page.Locator("#selection-clear").ClickAsync();
    }

    [Fact]
    public async Task While_a_dialog_is_open_the_listing_is_loaded_again_once_that_closes()
    {
        await StartCopyAsync("ongoing-dialog-ui");
        _ = await Page.EvaluateAsync("() => { window.isSamePage = true; }");
        await Page.Locator("#operations-button").ClickAsync();
        await Expect(Page.Locator(".modal.show")).ToBeVisibleAsync();

        _release.Set();

        await Expect(Arriving).ToHaveCountAsync(0);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.True(await Page.EvaluateAsync<bool>("() => window.isSamePage === true"));
        await Page.Keyboard.PressAsync("Escape");
        await Expect(RowOf(Page, "team/ongoing-dialog-ui")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task What_is_being_typed_isnt_lost_and_the_listing_is_loaded_again_after_it()
    {
        await StartCopyAsync("ongoing-typing-ui");
        ILocator name = Page.Locator("#rename-input");
        await name.FillAsync("half a na");

        _release.Set();

        await Expect(Arriving).ToHaveCountAsync(0);
        await Task.Delay(700, TestContext.Current.CancellationToken);
        await Expect(name).ToHaveValueAsync("half a na");
        await name.BlurAsync();
        await Expect(RowOf(Page, "team/ongoing-typing-ui")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_copy_that_is_cancelled_leaves_the_listing_as_it_was_and_is_selected_again()
    {
        await StartCopyAsync("ongoing-cancel-ui");
        await Expect(Page.Locator("#selection-actions")).ToBeHiddenAsync();

        StorageOperations operations = App.Services.GetRequiredService<StorageOperations>();
        Assert.True(await Page.EvaluateAsync<bool>("async id => { await runningOperations.cancel(id); return true; }",
            Assert.Single(operations.Running).Id.ToString()));
        _release.Set();

        await Expect(Arriving).ToHaveCountAsync(0);
        await Expect(Page.Locator("#selection-count")).ToHaveAttributeAsync("data-count", "1");
        Assert.False(Tree.Exists("team/ongoing-cancel-ui"));
        await Page.Locator("#selection-clear").ClickAsync();
    }
}
