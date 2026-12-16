using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.RecentlyOpened;

namespace Notes.Tests.Ui.Live;

/// <summary>
/// "Recently opened" at the end of a listing (_RecentlyOpened.ts), and how a page knows its tab (live.ts). Each test has an app of
/// its own, as the tabs of the others would be in it.
/// </summary>
public sealed class RecentlyOpenedUiTests : IAsyncLifetime
{
    private sealed class Pages(UiFixture fixture) : UiTest(fixture)
    {
        public IBrowserContext Browser => Context;
        public IPage First => Page;
        public Task<IBrowserContext> OtherBrowserAsync() => NewContextAsync(Users.Alice);
    }

    private readonly UiFixture _fixture = new();
    private Pages _pages = null!;

    private IBrowserContext Browser => _pages.Browser;
    private IPage Listing => _pages.First;
    private ILocator Group => Listing.Locator("#recently-opened-group");
    private ILocator Links => Group.Locator("a");

    public async ValueTask InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _pages = new Pages(_fixture);
        await _pages.InitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _pages.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    /// <summary>Opens the address in the tab, later than any page before by the app's clock, and waits until the server counts it.</summary>
    private async Task GoToAsync(IPage page, string address)
    {
        _fixture.App.Time.Advance(TimeSpan.FromMilliseconds(10));
        _ = await page.GotoAsync(address);
        await CountedAsync(address);
    }

    private Task CountedAsync(string address)
        => WaitAsync(() => _fixture.App.Services.GetRequiredService<TabSessions>().RecentEntriesOf(Users.Alice.Sub!).FirstOrDefault()
            == address.Split('?')[0].Trim('/'), "the server counts " + address);

    private static async Task WaitAsync(Func<bool> condition, string what)
    {
        for (DateTime giveUp = DateTime.UtcNow.AddSeconds(10); !condition(); await Task.Delay(20, TestContext.Current.CancellationToken))
            Assert.True(DateTime.UtcNow < giveUp, "Timed out waiting until " + what);
    }

    /// <summary>Waits until the listing shows exactly these entries, by the tooltips of their links.</summary>
    private async Task ExpectAsync(params string[] paths)
    {
        string[] shown = [];
        for (DateTime giveUp = DateTime.UtcNow.AddSeconds(15); DateTime.UtcNow < giveUp; await Task.Delay(100, TestContext.Current.CancellationToken))
        {
            shown = await Links.EvaluateAllAsync<string[]>("links => links.map(link => link.title)");
            if (shown.SequenceEqual(paths))
                return;
        }
        Assert.Equal(paths, shown);
    }

    [Fact]
    public async Task A_tab_is_listed_by_the_last_page_it_went_to_also_once_it_is_closed()
    {
        await GoToAsync(Listing, "/");
        await Assertions.Expect(Group).ToBeHiddenAsync();
        IPage tab = await Browser.NewPageAsync();
        await GoToAsync(tab, "/docs/a.md");
        await ExpectAsync("docs/a.md");
        await GoToAsync(tab, "/docs/nested/b.md");
        await ExpectAsync("docs/nested/b.md");
        IPage other = await Browser.NewPageAsync();
        await GoToAsync(other, "/team/plan.md");
        await ExpectAsync("team/plan.md", "docs/nested/b.md");

        await tab.CloseAsync();
        await other.CloseAsync();
        await GoToAsync(Listing, "/");
        await ExpectAsync("team/plan.md", "docs/nested/b.md");

        await Assertions.Expect(Group).ToBeVisibleAsync();
        await Assertions.Expect(Group.Locator(".recent-entry-folder")).ToHaveTextAsync(["team", "docs/nested"]);
        await Links.Nth(1).ClickAsync();
        await Assertions.Expect(Listing).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/docs/nested/b.md$"));
    }

    [Fact]
    public async Task A_tab_opened_by_a_page_is_a_tab_of_its_own()
    {
        await GoToAsync(Listing, "/");
        IPage tab = await Browser.NewPageAsync();
        await GoToAsync(tab, "/docs/a.md");
        // (It starts with a copy of what the tab keeps)
        _fixture.App.Time.Advance(TimeSpan.FromMilliseconds(10));
        _ = await tab.RunAndWaitForPopupAsync(() => tab.EvaluateAsync("() => { window.open('/team/plan.md', '_blank'); }"));

        await ExpectAsync("team/plan.md", "docs/a.md");
    }

    [Fact]
    public async Task What_is_open_on_another_device_is_listed_as_many_as_the_option_says()
    {
        await GoToAsync(Listing, "/?recentlyOpened=1");
        await using IBrowserContext otherDevice = await _pages.OtherBrowserAsync();
        await GoToAsync(await otherDevice.NewPageAsync(), "/docs/a.md");
        await ExpectAsync("docs/a.md");
        await GoToAsync(await otherDevice.NewPageAsync(), "/team/plan.md");
        await ExpectAsync("team/plan.md");
    }

    [Fact]
    public async Task The_focus_stays_on_an_entry_while_others_come()
    {
        await GoToAsync(Listing, "/");
        await using IBrowserContext otherBrowser = await _pages.OtherBrowserAsync();
        await GoToAsync(await otherBrowser.NewPageAsync(), "/docs/a.md");
        await ExpectAsync("docs/a.md");

        await Links.First.FocusAsync();

        await GoToAsync(await otherBrowser.NewPageAsync(), "/team/plan.md");
        await ExpectAsync("team/plan.md", "docs/a.md");
        await Assertions.Expect(Links.Nth(1)).ToBeFocusedAsync();

        if (Environment.GetEnvironmentVariable("NOTES_UI_SCREENSHOT") is { } path)
            _ = await Listing.ScreenshotAsync(new PageScreenshotOptions { Path = path });
    }
}
