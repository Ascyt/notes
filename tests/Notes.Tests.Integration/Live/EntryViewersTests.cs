using System.Text.Json;
using Notes.Features.Live.Tabs;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// Who else has the entries of a directory open, as its page is told for the listing (EntryViewersLiveUpdates): by the entry's name, a folder
/// for anything inside it too, never the page's own user, and only where both users may see it. Each test has an app of its own (the tabs
/// of other tests would count).
/// </summary>
public sealed class EntryViewersTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly string[] Messages = [EntryViewersLiveUpdates.MessageName];
    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private async Task<LiveClient> TabAsync(TestUser user, string entry)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, Messages, Cancellation, entryPath: entry);
        _pages.Add(page);
        return page;
    }

    private Task<JsonElement> ViewersAsync(LiveClient page, Func<JsonElement, bool> condition)
        => page.WaitForAsync(EntryViewersLiveUpdates.MessageName, condition, Cancellation);

    private static JsonElement Entries(JsonElement viewers) => viewers.GetProperty("entries");

    // The names of users, "!" after those who edit
    private static string[] NamesOf(JsonElement users)
        => [.. users.EnumerateArray().Select(user => user.GetProperty("name").GetString() + (user.GetProperty("editing").GetBoolean() ? "!" : ""))];

    // The names of the users told for each entry of the listing
    private static Dictionary<string, string[]> Named(JsonElement viewers)
        => Entries(viewers).EnumerateArray().ToDictionary(entry => entry.GetProperty("entry").GetString()!, entry => NamesOf(entry.GetProperty("users")));

    private static string[] Here(JsonElement viewers) => NamesOf(viewers.GetProperty("here"));

    [Fact]
    public async Task A_directory_is_told_who_else_has_its_entries_open_a_folder_also_for_what_is_inside_it()
    {
        LiveClient alices = await TabAsync(Users.Alice, "docs");
        _ = await TabAsync(Users.Carol, "docs/a.md");
        _ = await TabAsync(Users.Carol, "docs/nested/b.md");
        _ = await TabAsync(Users.Admin, "docs/nested");
        // Her own other tab isn't told
        _ = await TabAsync(Users.Alice, "docs/a.md");

        // (Each tab that opens is told on its own: until the last one is there)
        JsonElement viewers = await ViewersAsync(alices,
            list => Named(list) is var entries && entries.ContainsKey("a.md") && entries.TryGetValue("nested", out string[]? users) && users.Length == 2);

        Dictionary<string, string[]> named = Named(viewers);
        Assert.Equal(["a.md", "nested"], named.Keys.Order());
        Assert.Equal(["carol"], named["a.md"]);
        Assert.Equal(["admin", "carol"], named["nested"]);
    }

    [Fact]
    public async Task One_who_edits_live_has_the_pencil_and_a_tab_that_closes_is_gone()
    {
        LiveClient alices = await TabAsync(Users.Alice, "docs");
        LiveClient admins = await TabAsync(Users.Admin, "docs/a.md");
        _ = await ViewersAsync(alices, list => Entries(list).GetArrayLength() == 1);

        _ = await admins.InvokeAsync("JoinDocument", [null], Cancellation);
        _ = await ViewersAsync(alices, list => Entries(list).GetArrayLength() == 1 && Named(list)["a.md"] is ["admin!"]);

        await admins.DisposeAsync();
        _ = await ViewersAsync(alices, list => Entries(list).GetArrayLength() == 0);
    }

    [Fact]
    public async Task What_the_page_may_not_open_or_isnt_listed_for_it_is_not_told()
    {
        Tree.Config("docs/quiet", Cfg.Folder(Cfg.Perms(listedDeny: ["u:alice"])));
        _ = Tree.File("docs/quiet/c.md", "c");
        LiveClient alices = await TabAsync(Users.Alice, "");
        LiveClient alicesDocs = await TabAsync(Users.Alice, "docs");
        // In a folder Alice can't open, and in one that isn't listed for her
        _ = await TabAsync(Users.Carol, "vault/secret.md");
        _ = await TabAsync(Users.Carol, "docs/quiet/c.md");
        // (Something both see, so that the message has come once everything above was there)
        _ = await TabAsync(Users.Carol, "readme.md");

        JsonElement root = await ViewersAsync(alices, list => Entries(list).GetArrayLength() > 0);
        Assert.Equal(["readme.md"], Named(root).Keys);
        _ = await TabAsync(Users.Carol, "docs/a.md");
        JsonElement docs = await ViewersAsync(alicesDocs, list => Entries(list).GetArrayLength() > 0);
        Assert.Equal(["a.md"], Named(docs).Keys);
    }

    [Fact]
    public async Task A_tab_that_claims_what_its_user_may_not_open_counts_nowhere()
    {
        LiveClient alices = await TabAsync(Users.Alice, "team");
        // Bob may not read what only the team may
        _ = await TabAsync(Users.Bob, "team/plan.md");
        _ = await TabAsync(Users.Carol, "team/sub");

        JsonElement viewers = await ViewersAsync(alices, list => Entries(list).GetArrayLength() > 0);

        Assert.Equal(["sub"], Named(viewers).Keys);
    }

    [Fact]
    public async Task A_page_is_told_who_else_has_its_entry_open_and_who_edits_it()
    {
        LiveClient alicesFile = await TabAsync(Users.Alice, "docs/a.md");
        LiveClient alicesDocs = await TabAsync(Users.Alice, "docs");
        _ = await TabAsync(Users.Carol, "docs/a.md");
        LiveClient admins = await TabAsync(Users.Admin, "docs/a.md");
        _ = await TabAsync(Users.Carol, "docs");

        _ = await ViewersAsync(alicesFile, list => Here(list) is ["admin", "carol"]);
        JsonElement docs = await ViewersAsync(alicesDocs, list => Here(list) is ["carol"]);
        // (The page of a file has no listing)
        Assert.Equal(0, Entries(alicesFile.AllOf(EntryViewersLiveUpdates.MessageName).Last()).GetArrayLength());
        Assert.Equal(["admin", "carol"], Named(docs)["a.md"]);

        _ = await admins.InvokeAsync("JoinDocument", [null], Cancellation);
        _ = await ViewersAsync(alicesFile, list => Here(list) is ["admin!", "carol"]);
    }
}
