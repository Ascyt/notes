using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.RecentlyOpened;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// What the page of a directory is told its user recently opened further down in it (RecentlyOpenedLiveUpdates): the last entry of each tab,
/// open or closed, never what is behind a password or the user can't find. Each test has an app of its own (the tabs of other tests would
/// count).
/// </summary>
public sealed class RecentlyOpenedTests() : PasswordTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string Message = RecentlyOpenedLiveUpdates.MessageName;

    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private async Task<LiveClient> OpenAsync(TestUser user, string entry, Guid? tab = null, string? cookie = null,
        DateTimeOffset? openedAt = null, Guid? page = null)
    {
        // Each page is opened after the one before, by the app's clock
        App.Time.Advance(TimeSpan.FromMilliseconds(10));
        // (The client is connected before the server counts the page, which it says with Changed)
        TabSessions sessions = App.Services.GetRequiredService<TabSessions>();
        TaskCompletionSource counted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void changed() => counted.TrySetResult();
        sessions.Changed += changed;
        LiveClient opened = await LiveClient.ConnectAsync(App, user, [Message], Cancellation, entryPath: entry, tabId: tab ?? Guid.NewGuid(),
            cookie: cookie, openedAt: openedAt, pageId: page);
        _pages.Add(opened);
        await counted.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        sessions.Changed -= changed;
        return opened;
    }

    /// <summary>Opens the entry in a tab of its own and closes it.</summary>
    private async Task VisitAsync(TestUser user, string entry, Guid? tab = null, string? cookie = null)
        => await (await OpenAsync(user, entry, tab, cookie)).DisposeAsync();

    private static string[] PathsOf(JsonElement entries) => [.. entries.EnumerateArray().Select(entry => entry.GetString()!)];

    /// <summary>Waits until the page shows exactly these entries.</summary>
    private async Task<JsonElement> ExpectAsync(LiveClient page, params string[] paths)
    {
        try
        {
            return await page.WaitForAsync(Message, entries => PathsOf(entries).SequenceEqual(paths), Cancellation);
        }
        catch (TimeoutException)
        {
            Assert.Equal(paths, page.AllOf(Message) is [.., JsonElement last] ? PathsOf(last) : null);
            throw;
        }
    }

    [Fact]
    public async Task Tabs_are_told_the_latest_first_with_what_the_row_shows()
    {
        LiveClient root = await OpenAsync(Users.Alice, "");
        await VisitAsync(Users.Alice, "docs/nested");
        await VisitAsync(Users.Alice, "docs/nested/b.md");
        await VisitAsync(Users.Alice, "team/plan.md");

        _ = await ExpectAsync(root, "team/plan.md", "docs/nested/b.md", "docs/nested");

        string rows = await BodyOf(await Client.GetAsync(Users.Alice, "/?fragment=recently-opened&max=2"));
        Assert.Equal(["team/plan.md", "docs/nested/b.md"], Regex.Matches(rows, "data-path=\"([^\"]+)\"").Select(row => row.Groups[1].Value));
        Assert.Matches("href=\"/docs/nested/b.md\" title=\"docs/nested/b.md\"[^>]*data-has-editor=\"true\"[^>]*>b.md</a>", rows);
        Assert.Matches("recent-entry-folder[^>]*>docs/nested<", rows);
        // The page itself only says that they are loading, where there may be some
        Assert.Contains("loading-extra", await BodyOf(await Client.GetAsync(Users.Alice, "/")));
        Assert.DoesNotContain("loading-extra", await BodyOf(await Client.GetAsync(Users.Alice, "/mixed")));
    }

    [Fact]
    public async Task What_the_tab_showed_before_is_left_out_before_its_page_is_counted()
    {
        Guid tab = Guid.NewGuid();
        await VisitAsync(Users.Alice, "docs/a.md", tab);
        await VisitAsync(Users.Alice, "team/plan.md");

        string rows = await BodyOf(await Client.GetAsync(Users.Alice, $"/?fragment=recently-opened&max=5&tab={tab}"));

        Assert.Contains("data-path=\"team/plan.md\"", rows);
        Assert.DoesNotContain("data-path=\"docs/a.md\"", rows);
    }

    [Fact]
    public async Task Only_what_is_further_down_in_the_directory_is_told_to_it()
    {
        LiveClient docs = await OpenAsync(Users.Alice, "docs");
        LiveClient root = await OpenAsync(Users.Alice, "");
        LiveClient file = await OpenAsync(Users.Alice, "docs/a.md");
        // In the listing of docs itself, the directory itself is in that of the root, and another directory
        _ = Tree.File("docs/other.md", "o");
        await VisitAsync(Users.Alice, "docs/nested/b.md");
        await VisitAsync(Users.Alice, "docs/other.md");
        await VisitAsync(Users.Alice, "team");
        await VisitAsync(Users.Alice, "team/plan.md");

        _ = await ExpectAsync(root, "team/plan.md", "docs/other.md", "docs/nested/b.md", "docs/a.md");
        _ = await ExpectAsync(docs, "nested/b.md");
        _ = await ExpectAsync(file);
    }

    [Fact]
    public async Task A_tab_counts_with_the_last_entry_it_showed_open_or_closed()
    {
        Guid tab = Guid.NewGuid();
        LiveClient root = await OpenAsync(Users.Alice, "");
        await VisitAsync(Users.Alice, "docs/a.md", tab);
        LiveClient next = await OpenAsync(Users.Alice, "team/plan.md", tab);
        await VisitAsync(Users.Alice, "mixed/open.md");

        // Not the entry the tab went on from; and it stays as it is when the tab closes
        _ = await ExpectAsync(root, "mixed/open.md", "team/plan.md");
        await next.DisposeAsync();
        _ = await OpenAsync(Users.Alice, "docs/nested");
        _ = await ExpectAsync(root, "docs/nested", "mixed/open.md", "team/plan.md");
    }

    [Fact]
    public async Task A_page_that_connects_again_stays_where_it_was_one_that_is_loaded_again_comes_first()
    {
        Guid tab = Guid.NewGuid();
        LiveClient root = await OpenAsync(Users.Alice, "");
        LiveClient plan = await OpenAsync(Users.Alice, "team/plan.md", tab);
        _ = await OpenAsync(Users.Alice, "docs/a.md");
        await plan.DisposeAsync();

        _ = await OpenAsync(Users.Alice, "team/plan.md", tab, page: plan.PageId);
        _ = await ExpectAsync(root, "docs/a.md", "team/plan.md");
        _ = await OpenAsync(Users.Alice, "team/plan.md", tab);
        _ = await ExpectAsync(root, "team/plan.md", "docs/a.md");
    }

    [Fact]
    public async Task Nothing_behind_a_password_is_told_also_while_it_is_unlocked()
    {
        (_, string? safe) = await UnlockAsync(Users.Alice, "/safe", SafePassword);
        Assert.NotNull(safe);
        LiveClient root = await OpenAsync(Users.Alice, "", cookie: safe);
        LiveClient inSafe = await OpenAsync(Users.Alice, "safe", cookie: safe);
        await VisitAsync(Users.Alice, "papers/plain.md");
        await VisitAsync(Users.Alice, "papers/pw.md");
        await VisitAsync(Users.Alice, "safe/inside.md", cookie: safe);
        await VisitAsync(Users.Alice, "safe/deeper/more.md", cookie: safe);
        await VisitAsync(Users.Alice, "docs/a.md");

        _ = await ExpectAsync(root, "docs/a.md", "papers/plain.md");
        _ = await ExpectAsync(inSafe);
        foreach (string name in new[] { "pw.md", "inside.md", "more.md" })
            Assert.DoesNotContain(root.AllOf(Message), entries => entries.GetRawText().Contains(name));
    }

    [Fact]
    public async Task What_the_user_may_not_open_isnt_listed_or_is_gone_is_not_told()
    {
        Tree.Config("docs/quiet", Cfg.Folder(Cfg.Perms(listedDeny: ["u:alice"])));
        _ = Tree.File("docs/quiet/c.md", "c");
        _ = Tree.File("docs/gone.md", "g");
        LiveClient root = await OpenAsync(Users.Alice, "");
        // (A page names what it has open itself: it can claim anything)
        foreach (string entry in new[] { "docs/a.md", "vault/secret.md", "mixed/locked.md", "docs/quiet/c.md", "docs/missing.md", "../x/y", "docs/gone.md" })
            await VisitAsync(Users.Alice, entry);
        File.Delete(Path.Combine(Tree.Root, "docs", "gone.md"));
        await VisitAsync(Users.Alice, "team/plan.md");

        _ = await ExpectAsync(root, "team/plan.md", "docs/a.md");
        Assert.DoesNotContain(root.AllOf(Message), entries => entries.GetRawText().Contains("secret.md"));
    }

    [Fact]
    public async Task Each_user_is_told_their_own_only_admins_too()
    {
        LiveClient alices = await OpenAsync(Users.Alice, "");
        LiveClient admins = await OpenAsync(Users.Admin, "");
        await VisitAsync(Users.Carol, "docs/nested/b.md");
        await VisitAsync(Users.Admin, "team/plan.md");
        await VisitAsync(Users.Alice, "docs/a.md");

        _ = await ExpectAsync(alices, "docs/a.md");
        _ = await ExpectAsync(admins, "team/plan.md");
    }

    [Fact]
    public async Task An_entry_opened_in_several_tabs_is_told_once_where_it_was_opened_last()
    {
        LiveClient root = await OpenAsync(Users.Alice, "");
        await VisitAsync(Users.Alice, "docs/a.md");
        await VisitAsync(Users.Alice, "team/plan.md");
        await VisitAsync(Users.Alice, "DOCS/a.md");

        _ = await ExpectAsync(root, "docs/a.md", "team/plan.md");
    }

    [Fact]
    public async Task When_a_page_was_opened_is_its_own_word_only_if_it_was_open_before_the_app_started()
    {
        DateTimeOffset start = App.Time.GetUtcNow();
        LiveClient root = await OpenAsync(Users.Alice, "");
        App.Time.Advance(TimeSpan.FromMinutes(1));
        _ = await OpenAsync(Users.Alice, "docs/a.md");
        // Its clock is behind, but not so far that it says it was open before the start
        _ = await OpenAsync(Users.Alice, "team/plan.md", openedAt: start + TimeSpan.FromSeconds(30));
        _ = await ExpectAsync(root, "team/plan.md", "docs/a.md");

        _ = await LiveClient.ConnectAsync(App, Users.Alice, [], Cancellation, entryPath: "mixed/open.md", tabId: Guid.NewGuid(),
            openedAt: start - TimeSpan.FromHours(1));
        _ = await ExpectAsync(root, "team/plan.md", "docs/a.md", "mixed/open.md");
    }

    [Fact]
    public async Task The_listing_has_room_for_as_many_as_the_option_says()
    {
        Assert.Equal("5", await MaxEntriesAsync(Users.Alice, "/docs"));
        Assert.Equal("7", await MaxEntriesAsync(Users.Alice, "/docs?recentlyOpened=7"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "recentlyOpened": 2 }"""));
        Assert.Equal("2", await MaxEntriesAsync(Users.Alice, "/docs"));
        Assert.Equal("5", await MaxEntriesAsync(Users.Alice, "/"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "recentlyOpened": 0 }"""));
        Assert.Null(await MaxEntriesAsync(Users.Alice, "/docs"));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "recentlyOpened": 51 }"""));
        // Nobody who isn't logged in has a live connection
        Assert.Null(await MaxEntriesAsync(Users.Anonymous, "/docs"));
    }

    /// <summary>How many entries the part of the listing has at most, or null if there is no such part.</summary>
    private async Task<string?> MaxEntriesAsync(TestUser user, string address)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address);
        await AssertStatus(HttpStatusCode.OK, response);
        Match group = Regex.Match(await BodyOf(response), "id=\"recently-opened\"[^>]*data-max-entries=\"(\\d+)\"");
        return group.Success ? group.Groups[1].Value : null;
    }
}
