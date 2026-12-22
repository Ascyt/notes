using System.Net;
using System.Text.Json.Nodes;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Runner;

/// <summary>
/// Where a runner query leads (<c>?runner=</c>): followed like a path from the entry's directory, by a part of each name, and only through what
/// the listing shows the user.
/// </summary>
public sealed class RunnerTests(NotesAppFactory app) : PasswordTest(app)
{
    /// <summary>The address the query leads to from the page, or null where it leads nowhere (404).</summary>
    private async Task<string?> RunAsync(TestUser user, string page, string query)
        => (await AnswerAsync(user, page, query))?.Address;

    /// <summary>The whole answer to the query from the page, or null where it leads nowhere (404).</summary>
    private async Task<RunnerAnswer?> AnswerAsync(TestUser user, string page, string query)
    {
        HttpResponseMessage response = await Client.GetAsync(user, page + "?runner=" + Uri.EscapeDataString(query));
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        await AssertStatus(HttpStatusCode.OK, response);
        return await RunnerAnswer.ReadAsync(response, Cancellation);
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
    [InlineData("/", "//docs///nested", "/docs/nested")]
    // The first of the listing: drop comes before docs (by name, descending)
    [InlineData("/", "d", "/drop")]
    public async Task A_query_is_followed_like_a_path(string page, string query, string expected)
        => Assert.Equal(expected, await RunAsync(Users.Alice, page, query));

    private void Redirects(string directory, string redirects)
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig(directory) ?? Cfg.Folder())!.AsObject();
        config["options"] = new JsonObject { ["redirects"] = JsonNode.Parse(redirects) };
        Tree.Config(directory, config.ToJsonString());
    }

    [Fact]
    public async Task The_whole_short_name_of_a_redirect_comes_before_every_entry()
    {
        // "te" would be team, and "nest" nested
        Redirects("", """{ "te": "/docs/a.md?edit", "Out": "https://example.com/x" }""");
        Redirects("docs", """{ "nest": { "to": "/team", "title": "The team" } }""");

        RunnerAnswer answer = (await AnswerAsync(Users.Alice, "/", "TE"))!;
        Assert.Equal("/docs/a.md?edit", answer.Address);
        Assert.Equal(("te", "te", "→ /docs/a.md?edit", "/te"), (answer.Results[0].Name, answer.Results[0].ShownName, answer.Results[0].Detail,
            answer.Results[0].Completion));
        // What else matches is listed below it
        Assert.Contains(answer.Results.Skip(1), entry => entry.Path == "/team" && entry.Detail is null);

        Assert.Equal("https://example.com/x", await RunAsync(Users.Alice, "/docs/nested", "/out"));
        RunnerAnswer.Entry named = (await AnswerAsync(Users.Alice, "/docs", "nest"))!.Results[0];
        Assert.Equal(("nest", "The team", "/team/"), (named.Name, named.ShownName, named.Completion));
    }

    [Fact]
    public async Task A_short_name_before_the_last_part_goes_on_in_the_directory_it_leads_to()
    {
        Redirects("", """{ "cats": "/docs?zoom=150", "do": "https://example.com", "closed": "/vault" }""");

        Assert.Equal("/docs/nested/b.md", await RunAsync(Users.Alice, "/", "cats/nest/b"));
        Assert.Contains((await AnswerAsync(Users.Alice, "/", "cats/"))!.Results, entry => entry.Path == "/docs/a.md");
        // Another site has no entries: the part is matched as if it were no short name
        Assert.Equal("/docs/a.md", await RunAsync(Users.Alice, "/", "do/a"));
        // Nor does it lead into what the user may not read
        Assert.Null(await RunAsync(Users.Alice, "/", "closed/secret"));
    }

    [Fact]
    public async Task Only_the_whole_short_name_counts_and_only_where_the_directory_may_be_read()
    {
        Redirects("", """{ "unlisted-one": "/docs", "listed-one": { "to": "/docs", "title": "Shown", "listed": true } }""");
        Redirects("vault", """{ "inside": "/docs" }""");

        Assert.Null(await RunAsync(Users.Alice, "/", "unlisted-on"));
        Assert.Null(await RunAsync(Users.Alice, "/", "listed-on"));
        Assert.Null(await RunAsync(Users.Alice, "/", "Shown"));
        Assert.Null(await RunAsync(Users.Alice, "/", "vault/inside"));
        Assert.Equal("/docs", await RunAsync(Users.Alice, "/", "unlisted-one"));
    }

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
        Assert.Equal("/safe/inside.md", (await RunnerAnswer.ReadAsync(unlocked, Cancellation)).Address);
    }

    [Fact]
    public async Task The_results_are_what_the_last_part_matches_best_first()
    {
        Tree.File("run/b-alpha.txt", "x");
        Tree.File("run/alp.png", "x");
        Tree.File("run/x.md", "# Alpha title\ntext");
        Tree.File("run/alpha/inner.md", "x");
        Tree.File("run/other.md", "x");

        RunnerAnswer answer = (await AnswerAsync(Users.Alice, "/", "ru/alp"))!;

        // The starts of the shown names first (directories, files, media), then where they only contain it
        Assert.Equal(["/run/alpha", "/run/x.md", "/run/alp.png", "/run/b-alpha.txt"], answer.Results.Select(entry => entry.Path));
        Assert.Equal(answer.Results[0].Address, answer.Address);
        Assert.Equal(("x.md", "Alpha title", "x.md"), (answer.Results[1].Name, answer.Results[1].ShownName, answer.Results[1].Detail));
        // Tab puts a slash after a directory, not after a file
        Assert.Equal(("/run/alpha/", "/run/x.md"), (answer.Results[0].Completion, answer.Results[1].Completion));
        Assert.Equal(("alpha", "alpha"), (answer.Results[0].Name, answer.Results[0].ShownName));
        Assert.NotEqual(answer.Results[0].Icon, answer.Results[1].Icon);
        Assert.False(answer.More);
    }

    [Theory]
    [InlineData("/docs/nested", "..", "/docs", "docs")]
    [InlineData("/docs/nested", "/", "/", "/")]
    [InlineData("/docs", ".", "/docs", "docs")]
    public async Task Where_nothing_is_matched_the_directory_it_goes_to_is_the_result(string page, string query, string path, string name)
    {
        RunnerAnswer answer = (await AnswerAsync(Users.Alice, page, query))!;

        RunnerAnswer.Entry result = Assert.Single(answer.Results);
        Assert.Equal((path, name, answer.Address), (result.Path, result.Name, result.Address));
    }

    [Theory]
    [InlineData("/", "ru/")]
    [InlineData("/run", "./")]
    [InlineData("/run/alpha", "..//")]
    public async Task A_trailing_slash_lists_what_is_in_the_directory(string page, string query)
    {
        Tree.File("run/b.txt", "x");
        Tree.File("run/a.png", "x");
        Tree.File("run/z.md", "# Title\ntext");
        Tree.File("run/alpha/inner.md", "x");

        RunnerAnswer answer = (await AnswerAsync(Users.Alice, page, query))!;

        // All of it, as the listing has it: directories, files, media, the largest name first
        Assert.Equal(["/run/alpha", "/run/z.md", "/run/b.txt", "/run/a.png"], answer.Results.Select(entry => entry.Path));
        Assert.Equal("/run/alpha", answer.Address);
    }

    [Fact]
    public async Task A_trailing_slash_after_an_empty_directory_goes_to_it()
    {
        _ = Tree.Dir("run/empty");

        RunnerAnswer answer = (await AnswerAsync(Users.Alice, "/", "run/empty/"))!;

        Assert.Equal("/run/empty", Assert.Single(answer.Results).Path);
    }

    [Fact]
    public async Task A_trailing_slash_after_a_file_leads_nowhere()
    {
        Tree.File("run/only.md", "x");

        Assert.Null(await AnswerAsync(Users.Alice, "/", "run/only.md/"));
    }

    [Fact]
    public async Task Results_a_password_locks_are_marked()
    {
        RunnerAnswer.Entry locked = (await AnswerAsync(Users.Alice, "/", "saf"))!.Results[0];
        Assert.True(locked.PasswordLocked);
        // Nothing in it is listed without the password: Tab puts no slash after it
        Assert.Equal("/safe", locked.Completion);
        Assert.False((await AnswerAsync(Users.Alice, "/", "docs"))!.Results[0].PasswordLocked);
    }

    [Fact]
    public async Task Only_the_first_hundred_results_are_listed()
    {
        for (int i = 0; i < 101; i++)
            Tree.File($"many/f{i:000}.txt", "x");

        RunnerAnswer answer = (await AnswerAsync(Users.Alice, "/", "many/f"))!;

        Assert.Equal(100, answer.Results.Length);
        Assert.True(answer.More);
        // The listing's order: the largest name first
        Assert.Equal("/many/f100.txt", answer.Results[0].Path);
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
    public async Task Names_and_titles_are_shown_as_text()
    {
        Tree.File("run/x.md", "# <b>bold</b> & co");

        HttpResponseMessage response = await Client.GetAsync(Users.Alice, "/?runner=run/x");

        Assert.DoesNotContain("<b>", await BodyOf(response));
        Assert.DoesNotContain("<html", await BodyOf(response));
    }

    [Fact]
    public async Task Nothing_changes_on_disk()
    {
        string before = Tree.Snapshot();
        _ = await RunAsync(Users.Alice, "/", "doc/nest/b");
        _ = await RunAsync(Users.Alice, "/", "zzz");
        Assert.Equal(before, Tree.Snapshot());
    }
}
