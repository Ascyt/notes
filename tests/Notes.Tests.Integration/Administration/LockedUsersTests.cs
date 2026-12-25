using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Auth;
using Notes.Features.Auth.Locking;
using Notes.Features.Editor.Live;
using Notes.Features.Live;
using Notes.Features.Live.Tabs;

namespace Notes.Tests.Integration.Administration;

/// <summary>
/// Locking a user (LockedUsers, the hub's SetUserLocked): a locked user still reads what they may read, but changes nothing; only admins lock,
/// nobody locks an admin; the lock is kept in the store (Keycloak, here TestUserLocks), and what the store has is taken up on a refresh. Each
/// test has an app of its own (who is locked is the app's).
/// </summary>
public sealed class LockedUsersTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly string[] Messages = [OpenTabsLiveUpdates.MessageName, LiveDocuments.EditMessage];
    private readonly List<LiveClient> _pages = [];

    private LockedUsers LockedUsers => App.Services.GetRequiredService<LockedUsers>();

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private async Task<LiveClient> PageAsync(TestUser user, string entry = "docs")
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, Messages, Cancellation, entryPath: entry);
        _pages.Add(page);
        // (A client is connected before the server knows its page, and only who has a page open can be locked)
        LiveConnections connections = App.Services.GetRequiredService<LiveConnections>();
        for (DateTime giveUp = DateTime.UtcNow.AddSeconds(10); connections.Open.All(open => open.PageId != page.PageId);)
        {
            Assert.True(DateTime.UtcNow < giveUp, "The server doesn't know the page");
            await Task.Delay(5, Cancellation);
        }
        return page;
    }

    private static async Task<(bool Ok, bool Kept)> SetLockedAsync(LiveClient by, string userId, bool locked)
    {
        JsonElement answer = await by.InvokeAsync("SetUserLocked", [userId, locked], TestContext.Current.CancellationToken);
        return (answer.GetProperty("ok").GetBoolean(), answer.GetProperty("kept").GetBoolean());
    }

    private static bool IsLockedIn(JsonElement list, string userId)
        => list.EnumerateArray().Single(user => user.GetProperty("userId").GetString() == userId).GetProperty("isLocked").GetBoolean();

    [Fact]
    public async Task A_locked_user_reads_but_changes_nothing_until_unlocked()
    {
        LiveClient admins = await PageAsync(Users.Admin);
        _ = await PageAsync(Users.Alice);
        Tree.Perms("team", Cfg.PermsText(Cfg.Perms(configAllow: ["u:alice"], keywordsAllow: ["u:alice"])));
        AccessTree access = App.Services.GetRequiredService<AccessTree>();
        (ConfigAccess, KeywordsAccess) SettingsAccess() => (access.GetConfigAccess(Users.Alice.ToPrincipal(), Tree.Physical("team")),
            access.GetKeywordsAccess(Users.Alice.ToPrincipal(), Tree.Physical("team")));
        Assert.Equal((ConfigAccess.ReadAndWrite, KeywordsAccess.ReadAndWrite), SettingsAccess());

        Assert.Equal((true, true), await SetLockedAsync(admins, "alice-id", true));

        // Reads as before
        Assert.Equal((ConfigAccess.Read, KeywordsAccess.Read), SettingsAccess());
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/a.md"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs"));
        // Changes nothing: no save, no new entry, no delete, no rename
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/docs/a.md", "changed"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/docs?create=file"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.DeleteAsync(Users.Alice, "/docs/a.md"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/docs/a.md?rename=b.md"));
        Assert.Equal("a", Tree.Read("docs/a.md"));
        Assert.True(Tree.Exists("docs/a.md"));
        Assert.False(Tree.Exists("docs/b.md"));

        Assert.Equal((true, true), await SetLockedAsync(admins, "alice-id", false));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md", "changed"));
        Assert.Equal("changed", Tree.Read("docs/a.md"));
    }

    [Fact]
    public async Task A_page_that_edits_live_is_refused_once_its_user_is_locked()
    {
        LiveClient admins = await PageAsync(Users.Admin);
        LiveClient alices = await PageAsync(Users.Alice, "docs/a.md");
        _ = await alices.InvokeAsync("JoinDocument", [null], Cancellation);
        JsonElement before = await alices.InvokeAsync("EditDocument", [1L, 0, new object[] { 1, "!" }], Cancellation);
        Assert.True(before.GetProperty("ok").GetBoolean());

        _ = await SetLockedAsync(admins, "alice-id", true);

        JsonElement after = await alices.InvokeAsync("EditDocument", [2L, 1, new object[] { 2, "?" }], Cancellation);
        Assert.False(after.GetProperty("ok").GetBoolean());
        Assert.Equal("refused", after.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Only_an_admin_locks_nobody_locks_an_admin_and_only_a_user_with_a_page_open()
    {
        LiveClient admins = await PageAsync(Users.Admin);
        LiveClient alices = await PageAsync(Users.Alice);
        _ = await PageAsync(Users.Carol);

        Assert.False((await SetLockedAsync(alices, "carol-id", true)).Ok);
        Assert.False((await SetLockedAsync(admins, "admin-id", true)).Ok);
        // (Bob has no page open: who he is isn't known from here)
        Assert.False((await SetLockedAsync(admins, "bob-id", true)).Ok);
        Assert.Empty(App.UserLocks.Locked);

        Assert.True((await SetLockedAsync(admins, "carol-id", true)).Ok);
        Assert.Equal(["carol-id"], App.UserLocks.Locked);
    }

    [Fact]
    public async Task The_admins_list_and_the_users_own_pages_are_told_of_the_lock()
    {
        LiveClient admins = await PageAsync(Users.Admin);
        LiveClient alices = await PageAsync(Users.Alice);
        _ = await admins.WaitForAsync(OpenTabsLiveUpdates.MessageName, list => list.GetArrayLength() == 2, Cancellation);

        _ = await SetLockedAsync(admins, "alice-id", true);

        _ = await admins.WaitForAsync(OpenTabsLiveUpdates.MessageName, list => IsLockedIn(list, "alice-id"), Cancellation);
        _ = await alices.WaitForAsync(OpenTabsLiveUpdates.MessageName, list => IsLockedIn(list, "alice-id"), Cancellation);
        // (The page of the locked user marks them, see _Account)
        Assert.Contains("user-locked-badge", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
    }

    [Fact]
    public async Task A_lock_given_in_Keycloak_holds_after_the_next_refresh()
    {
        App.UserLocks.LockInConsole("alice-id");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md", "before"));

        await LockedUsers.RefreshAsync(Cancellation);

        Assert.True(LockedUsers.IsLocked(Users.Alice.ToPrincipal()));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/docs/a.md", "after"));
    }

    [Fact]
    public async Task A_lock_Keycloak_doesnt_keep_holds_until_restart_also_over_a_refresh()
    {
        LiveClient admins = await PageAsync(Users.Admin);
        _ = await PageAsync(Users.Alice);
        App.UserLocks.Fails = true;

        Assert.Equal((true, false), await SetLockedAsync(admins, "alice-id", true));

        App.UserLocks.Fails = false;
        await LockedUsers.RefreshAsync(Cancellation);
        Assert.True(LockedUsers.IsLocked(Users.Alice.ToPrincipal()));
        Assert.Empty(App.UserLocks.Locked);
    }
}
