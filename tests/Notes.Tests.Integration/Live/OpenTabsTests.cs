using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Editor.Live;
using Notes.Features.Live;
using Notes.Features.Live.Tabs;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// The list of open tabs (OpenTabsLiveUpdates) and closing a tab from another one (OpenTabs): who sees which tabs, what a tab says of itself,
/// and who may close which. Each test has an app of its own (its clock is moved).
/// </summary>
public sealed class OpenTabsTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly string[] Messages = [OpenTabsLiveUpdates.MessageName, OpenTabs.ClosedMessage, LiveDocuments.EditMessage];
    private static readonly DateTimeOffset LoadedAt = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    /// <summary>A tab of the user's on the entry (by default a folder).</summary>
    private async Task<LiveClient> TabAsync(TestUser user, string entry = "docs", Guid? pageId = null)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, Messages, Cancellation, entryPath: entry, pageId: pageId, openedAt: LoadedAt);
        _pages.Add(page);
        return page;
    }

    /// <summary>Waits until the page's list of open tabs is one the condition holds for (moving the clock, as changes are told in a while).</summary>
    private Task<JsonElement> ListAsync(LiveClient page, Func<JsonElement, bool> condition)
        => page.WaitForAsync(OpenTabsLiveUpdates.MessageName, condition, Cancellation, () => App.Time.Advance(TimeSpan.FromSeconds(1)));

    private static IEnumerable<string> UsersIn(JsonElement list) => list.EnumerateArray().Select(user => user.GetProperty("userId").GetString()!);

    private static int TabCount(JsonElement list) => list.EnumerateArray().Sum(user => user.GetProperty("tabs").GetArrayLength());

    private static JsonElement TabOf(JsonElement list, LiveClient page)
        => list.EnumerateArray().SelectMany(user => user.GetProperty("tabs").EnumerateArray())
            .Single(tab => tab.GetProperty("page").GetGuid() == page.PageId);

    [Fact]
    public async Task A_user_sees_their_own_tabs_with_what_each_has_open_and_an_admin_everyones_their_own_first()
    {
        LiveClient alicesFile = await TabAsync(Users.Alice, "docs/a b.md");
        LiveClient alicesRoot = await TabAsync(Users.Alice, "");
        _ = await TabAsync(Users.Carol);
        LiveClient admins = await TabAsync(Users.Admin);

        JsonElement alices = await ListAsync(alicesRoot, list => TabCount(list) == 2);
        Assert.Equal(["alice-id"], UsersIn(alices));
        JsonElement file = TabOf(alices, alicesFile);
        Assert.Equal("/docs/a%20b.md", file.GetProperty("entry").GetString());
        Assert.Equal(LoadedAt, file.GetProperty("opened").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, file.GetProperty("lastChange").ValueKind);
        Assert.False(file.GetProperty("editing").GetBoolean());
        Assert.Equal("/", TabOf(alices, alicesRoot).GetProperty("entry").GetString());

        JsonElement everyone = await ListAsync(admins, list => TabCount(list) == 4);
        Assert.Equal(["admin-id", "alice-id", "carol-id"], UsersIn(everyone));
        Assert.True(everyone[0].GetProperty("isAdmin").GetBoolean());
        Assert.Equal("carol", everyone[2].GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_tab_whose_connection_was_lost_stays_listed_for_a_moment_but_one_that_was_closed_goes_at_once()
    {
        LiveClient lost = await TabAsync(Users.Alice);
        LiveClient closed = await TabAsync(Users.Alice);
        LiveClient admins = await TabAsync(Users.Admin);
        _ = await ListAsync(admins, list => TabCount(list) == 3);
        LiveConnections connections = App.Services.GetRequiredService<LiveConnections>();

        // (Its page connects again on its own: until then it isn't shown to go)
        lost.LoseConnection();
        await Eventually(() => connections.Open.Count == 2);
        await Task.Delay(200, Cancellation);
        Assert.Equal(3, TabCount(admins.AllOf(OpenTabsLiveUpdates.MessageName)[^1]));

        await closed.DisposeAsync();
        _ = await admins.WaitForAsync(OpenTabsLiveUpdates.MessageName, list => TabCount(list) == 2, Cancellation);

        App.Time.Advance(LiveConnections.ReconnectGrace);
        JsonElement after = await admins.WaitForAsync(OpenTabsLiveUpdates.MessageName, list => TabCount(list) == 1, Cancellation);
        Assert.DoesNotContain(lost.PageId.ToString(), after.GetRawText());
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (DateTime end = DateTime.UtcNow.AddSeconds(10); !condition(); await Task.Delay(20, Cancellation))
            Assert.True(DateTime.UtcNow < end, "Timed out");
    }

    [Fact]
    public async Task A_page_of_the_app_itself_is_no_tab_in_the_list()
    {
        LiveClient entrys = await TabAsync(Users.Alice);
        LiveClient apps = await LiveClient.ConnectAsync(App, Users.Alice, Messages, Cancellation, openedAt: LoadedAt);
        _pages.Add(apps);
        LiveClient admins = await TabAsync(Users.Admin);

        // (The admin's list counts its own tab and the entry's: the app's page, which connected before it, isn't in it)
        JsonElement everyone = await ListAsync(admins, list => TabCount(list) == 2);
        _ = TabOf(everyone, entrys);
        Assert.DoesNotContain(apps.PageId.ToString(), everyone.GetRawText());
        JsonElement alices = await ListAsync(apps, list => TabCount(list) == 1);
        _ = TabOf(alices, entrys);
    }

    [Fact]
    public async Task A_tab_that_edits_its_file_live_is_marked_while_it_does()
    {
        _ = Tree.File("docs/a.md", "abc");
        LiveClient editing = await TabAsync(Users.Alice, "docs/a.md");
        _ = await ListAsync(editing, list => TabCount(list) == 1);

        _ = await editing.InvokeAsync("JoinDocument", [null], Cancellation);
        _ = await ListAsync(editing, list => TabOf(list, editing).GetProperty("editing").GetBoolean());

        _ = await editing.InvokeAsync("LeaveDocument", [], Cancellation);
        _ = await ListAsync(editing, list => !TabOf(list, editing).GetProperty("editing").GetBoolean());
    }

    [Fact]
    public async Task A_tab_that_closes_is_gone_from_the_list()
    {
        LiveClient staying = await TabAsync(Users.Alice);
        LiveClient leaving = await TabAsync(Users.Alice);
        _ = await ListAsync(staying, list => TabCount(list) == 2);

        await leaving.DisposeAsync();

        _ = await ListAsync(staying, list => TabCount(list) == 1);
    }

    [Fact]
    public async Task The_last_change_is_that_of_a_live_edit_or_a_save_made_from_the_tab()
    {
        _ = Tree.File("docs/a.md", "abc");
        _ = Tree.File("docs/b.md", "abc");
        LiveClient editing = await TabAsync(Users.Alice, "docs/a.md");
        LiveClient saving = await TabAsync(Users.Alice, "docs/b.md");
        _ = await editing.InvokeAsync("JoinDocument", [null], Cancellation);

        JsonElement edited = await editing.InvokeAsync("EditDocument", [1L, 0, new object[] { 3, "!" }], Cancellation);
        Assert.True(edited.GetProperty("ok").GetBoolean());
        await AssertStatus(HttpStatusCode.OK, await Client.SendAsync(Users.Alice, HttpMethod.Post, "/docs/b.md",
            new StringContent("saved", System.Text.Encoding.UTF8, "text/plain"), headers: saving.PageHeaders));

        JsonElement list = await ListAsync(editing, list => TabOf(list, editing).GetProperty("lastChange").ValueKind != JsonValueKind.Null
            && TabOf(list, saving).GetProperty("lastChange").ValueKind != JsonValueKind.Null);
        Assert.True(TabOf(list, editing).GetProperty("lastChange").GetDateTimeOffset() <= App.Time.GetUtcNow());
    }

    [Fact]
    public async Task A_tab_closed_from_another_one_is_told_and_cut_off_also_when_it_connects_again()
    {
        LiveClient closing = await TabAsync(Users.Alice);
        LiveClient closed = await TabAsync(Users.Alice);

        JsonElement answer = await closing.InvokeAsync("CloseTab", ["alice-id", closed.PageId], Cancellation);

        Assert.True(answer.GetProperty("ok").GetBoolean());
        _ = await closed.WaitForAsync(OpenTabs.ClosedMessage, _ => true, Cancellation);
        // (Cut off by the server a moment later, if the page didn't stop itself)
        App.Time.Advance(OpenTabs.ClosedAfter);
        await closed.Closed.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        Assert.False(closing.Closed.IsCompleted);

        // It missed the message, say, and connects again: it is told again
        LiveClient again = await TabAsync(Users.Alice, pageId: closed.PageId);
        _ = await again.WaitForAsync(OpenTabs.ClosedMessage, _ => true, Cancellation);
    }

    [Fact]
    public async Task Only_its_own_user_or_an_admin_may_close_a_tab()
    {
        LiveClient carols = await TabAsync(Users.Carol);
        LiveClient alices = await TabAsync(Users.Alice);
        LiveClient admins = await TabAsync(Users.Admin);

        JsonElement refused = await alices.InvokeAsync("CloseTab", ["carol-id", carols.PageId], Cancellation);
        Assert.False(refused.GetProperty("ok").GetBoolean());
        // (Naming itself as the user doesn't help: the tab is looked up under the user named)
        JsonElement misnamed = await alices.InvokeAsync("CloseTab", ["alice-id", carols.PageId], Cancellation);
        Assert.True(misnamed.GetProperty("ok").GetBoolean());
        await Task.Delay(200, Cancellation);
        Assert.False(carols.WasTold(OpenTabs.ClosedMessage));

        JsonElement closed = await admins.InvokeAsync("CloseTab", ["carol-id", carols.PageId], Cancellation);
        Assert.True(closed.GetProperty("ok").GetBoolean());
        _ = await carols.WaitForAsync(OpenTabs.ClosedMessage, _ => true, Cancellation);
    }
}
