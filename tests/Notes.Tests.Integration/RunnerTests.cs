using System.Net;
using System.Net.Http.Json;

namespace Notes.Tests.Integration;

/// <summary>
/// Where a runner query leads (<c>?runner=</c>): followed like a path from the entry's directory, by a part of each name, and only through what
/// the listing shows the user.
/// </summary>
public sealed class RunnerTests(NotesAppFactory app) : PasswordTest(app)
{
    private sealed record RunnerAnswer(string Address);

    /// <summary>The address the query leads to from the page, or null where it leads nowhere (404).</summary>
    private async Task<string?> RunAsync(TestUser user, string page, string query)
    {
        HttpResponseMessage response = await Client.GetAsync(user, page + "?runner=" + Uri.EscapeDataString(query));
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        await AssertStatus(HttpStatusCode.OK, response);
        return (await response.Content.ReadFromJsonAsync<RunnerAnswer>(Cancellation))!.Address;
    }

    [Theory]
    [InlineData("/", "doc/nest/b", "/docs/nested/b.md")]
    [InlineData("/", "docs/nested/b.md", "/docs/nested/b.md")]
    [InlineData("/docs", "NEST/B", "/docs/nested/b.md")]
    // From a file: from its folder
    [InlineData("/docs/a.md", "nest", "/docs/nested")]
    [InlineData("/docs/nested/b.md", "..", "/docs")]
    [InlineData("/docs/nested/b.md", "../../mix/op", "/mixed/open.md")]
    [InlineData("/docs/nested", "/team/pl", "/team/plan.md")]
    [InlineData("/docs/nested", "/", "/")]
    [InlineData("/docs", "../../../..", "/")]
    [InlineData("/docs", "./nested/.", "/docs/nested")]
    [InlineData("/", "//docs///nested//", "/docs/nested")]
    // The first of the listing: drop comes before docs (by name, descending)
    [InlineData("/", "d", "/drop")]
    public async Task A_query_is_followed_like_a_path(string page, string query, string expected)
        => Assert.Equal(expected, await RunAsync(Users.Alice, page, query));

    [Fact]
    public async Task Markdown_files_are_found_by_their_titles()
    {
        Tree.File("docs/zeta.md", "# Alpha guide\ntext");

        Assert.Equal("/docs/zeta.md", await RunAsync(Users.Alice, "/", "docs/alpha"));
        Assert.Equal("/docs/zeta.md", await RunAsync(Users.Alice, "/", "docs/a guide"));
        Assert.Equal("/readme.md", await RunAsync(Users.Alice, "/", "readm"));
    }

    [Fact]
    public async Task Only_directories_lead_on_before_the_last_part()
    {
        // The file "zet" is matched by its whole name, the directory "zetb" only by its start: but only the directory can be gone into
        Tree.File("zet", "x");
        Tree.File("zetb/inner.md", "x");

        Assert.Equal("/zetb/inner.md", await RunAsync(Users.Alice, "/", "zet/inner"));
    }

    [Theory]
    [InlineData("/vault/sec")]
    [InlineData("vault")]
    [InlineData("mixed/clo")]
    [InlineData("mixed/locked")]
    [InlineData("broken/x")]
    public async Task What_alice_may_not_read_is_never_matched_and_answers_like_nothing_found(string query)
    {
        HttpResponseMessage hidden = await Client.GetAsync(Users.Alice, "/?runner=" + Uri.EscapeDataString(query));
        HttpResponseMessage missing = await Client.GetAsync(Users.Alice, "/?runner=does-not-exist");

        // (Both are the error page, which names the address and the time: the status is what tells them apart, if anything)
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(missing.StatusCode, hidden.StatusCode);
    }

    [Fact]
    public async Task Who_may_read_it_finds_it()
        => Assert.Equal("/vault/secret.md", await RunAsync(Users.Carol, "/", "/vault/sec"));

    [Fact]
    public async Task Anonymous_users_find_only_what_they_may_read()
    {
        Assert.Null(await RunAsync(Users.Anonymous, "/", "team"));
        Assert.Equal("/docs/a.md", await RunAsync(Users.Anonymous, "/", "docs/a"));
    }

    [Fact]
    public async Task What_the_permissions_dont_list_is_not_matched()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(listedAllow: ["l"]), ("a.md", Cfg.Perms(listedDeny: ["l", "a"]))));

        Assert.Null(await RunAsync(Users.Alice, "/", "docs/a.md"));
        Assert.Equal("/docs/nested", await RunAsync(Users.Alice, "/", "docs/nested"));
    }

    [Fact]
    public async Task An_entry_a_password_locks_can_be_gone_to_but_not_into()
    {
        Assert.Equal("/safe", await RunAsync(Users.Alice, "/", "saf"));
        Assert.Equal("/papers/pw.md", await RunAsync(Users.Alice, "/", "papers/pw"));
        Assert.Null(await RunAsync(Users.Alice, "/", "safe/ins"));

        // With the password, what is in it is there to be found
        HttpResponseMessage unlocked = await WithPasswordAsync(Users.Alice, HttpMethod.Get, "/?runner=safe/ins", SafePassword);
        await AssertStatus(HttpStatusCode.OK, unlocked);
        Assert.Equal("/safe/inside.md", (await unlocked.Content.ReadFromJsonAsync<RunnerAnswer>(Cancellation))!.Address);
    }

    [Theory]
    [InlineData("")]
    [InlineData("%20%20")]
    public async Task An_empty_query_is_refused(string query)
        => await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/?runner=" + query));

    [Fact]
    public async Task A_query_longer_than_any_path_is_refused()
        => await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/?runner=" + new string('a', 5000)));

    [Fact]
    public async Task Nothing_changes_on_disk()
    {
        string before = Tree.Snapshot();
        _ = await RunAsync(Users.Alice, "/", "doc/nest/b");
        _ = await RunAsync(Users.Alice, "/", "zzz");
        Assert.Equal(before, Tree.Snapshot());
    }
}
