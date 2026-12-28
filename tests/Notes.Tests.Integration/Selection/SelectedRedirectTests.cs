using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Notes.Tests.Integration.Selection;

/// <summary>
/// Selecting redirects, and copying, moving, deleting and pinning them (docs/usage/organizing.md, Selecting redirects), alone and with entries.
/// /docs has the redirects "plan" (to a.md), "site" and "hidden" (not listed) for everyone. Alice may change the configuration of /docs and
/// /team, Bob may only read there and has "mine" (to a.md) in /docs of his own.
/// </summary>
public sealed class SelectedRedirectTests : IntegrationTest
{
    private const string OfDocs = """
        { "plan": { "to": "a.md", "title": "The plan", "listed": true }, "site": { "to": "https://example.com/", "listed": true }, "hidden": "/team" }
        """;

    public SelectedRedirectTests(NotesAppFactory app) : base(app)
    {
        SetRedirects("docs", OfDocs);
        SetRedirects("team", "{}");
    }

    private void SetRedirects(string directory, string redirects, string layer = "options")
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms(rwAllow: ["u:alice"], cdAllow: ["u:alice"], rwReadOnly: ["u:bob"], configAllow: ["u:alice"])))!.AsObject();
        config[layer] = new JsonObject { ["redirects"] = JsonNode.Parse(redirects) };
        Tree.Config(directory, config.ToJsonString());
    }

    private async Task GiveBobHisOwnAsync(string redirect = """{ "to": "a.md", "listed": true }""")
        => await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Bob, "/docs?preferences", $$"""{ "redirects": { "mine": {{redirect}} } }"""));

    private async Task<JsonNode> SelectAsync(TestUser user, string[] paths, params string[] redirects)
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(user, "/?selection=clear", new { }));
        HttpResponseMessage added = await Client.PostJsonAsync(user, "/?selection=add", new
        {
            paths,
            redirects = redirects.Select(path => new { directory = path[..Math.Max(0, path.LastIndexOf('/'))], shortName = path[(path.LastIndexOf('/') + 1)..] })
        });
        await AssertStatus(HttpStatusCode.OK, added);
        return JsonNode.Parse(await BodyOf(added))!;
    }

    private async Task<HttpResponseMessage> SendAsync(TestUser user, string address, string[] paths, params string[] redirects)
        => await Client.PostJsonAsync(user, address, new { version = (long)(await SelectAsync(user, paths, redirects))["version"]! });

    private static string[] RedirectsOf(JsonNode selection)
        => [.. selection["redirects"]!.AsArray().Select(redirect => redirect!["directory"] + "/" + redirect["shortName"])];

    private async Task<string[]> SelectedOf(TestUser user) => RedirectsOf(JsonNode.Parse(await BodyOf(await Client.GetAsync(user, "/?selection")))!);

    /// <summary>The redirect in the configuration of the directory, as JSON, or null.</summary>
    private string? InConfig(string directory, string shortName, string layer = "options")
        => JsonNode.Parse(Tree.ReadConfig(directory)!, documentOptions: new() { CommentHandling = JsonCommentHandling.Skip })?[layer]?["redirects"]?[shortName]?.ToJsonString();

    /// <summary>The short names under Redirects or Pinned in the listing, for the user.</summary>
    private async Task<string[]> ListedFor(TestUser user, string directory)
        => [.. System.Text.RegularExpressions.Regex.Matches(await BodyOf(await Client.GetAsync(user, "/" + directory)),
            "class=\"redirect-row[^>]*data-path=\"[^\"]*?([^\"/]+)\"").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

    // ---- Selecting

    [Fact]
    public async Task Only_what_the_listing_shows_the_user_can_be_selected()
    {
        await GiveBobHisOwnAsync();

        // Skipped without a word: not listed, of someone else, not there, in a directory that can't be opened or isn't there
        JsonNode alices = await SelectAsync(Users.Alice, ["docs/a.md"], "docs/PLAN", "docs/hidden", "docs/mine", "docs/none", "docs/a.md", "vault/x", "none/x");
        Assert.Equal(["docs/plan"], RedirectsOf(alices));
        Assert.Equal(["docs/a.md"], alices["paths"]!.AsArray().Select(path => (string)path!));
        Assert.Equal(["docs/mine", "docs/site"], RedirectsOf(await SelectAsync(Users.Bob, [], "docs/mine", "docs/site")));

        // Its box is ticked, and it is unselected by its name in any case
        Assert.Matches("class=\"redirect-row table-active\"[^>]*data-path=\"docs/site\"", await BodyOf(await Client.GetAsync(Users.Bob, "/docs")));
        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(Users.Bob, "/?selection=remove",
            new { redirects = new[] { new { directory = "Docs", shortName = "SITE" } } }));
        Assert.Equal(["docs/mine"], await SelectedOf(Users.Bob));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "redirects": [null] }""")]
    [InlineData("""{ "redirects": [{ "directory": "docs" }] }""")]
    [InlineData("""{ "redirects": ["docs/plan"] }""")]
    public async Task A_request_that_names_nothing_that_way_is_refused(string body)
        => await AssertStatus(HttpStatusCode.BadRequest,
            await Client.SendAsync(Users.Alice, HttpMethod.Post, "/?selection=add", new StringContent(body, System.Text.Encoding.UTF8, "application/json")));

    [Fact]
    public async Task The_card_is_told_whether_they_can_be_changed()
    {
        await GiveBobHisOwnAsync();

        Assert.Null((await SelectAsync(Users.Alice, [], "docs/plan"))["status"]!["redirectsDeniedReason"]);
        Assert.Null((await SelectAsync(Users.Bob, [], "docs/mine"))["status"]!["redirectsDeniedReason"]);
        Assert.NotNull((await SelectAsync(Users.Bob, [], "docs/mine", "docs/plan"))["status"]!["redirectsDeniedReason"]);
        SetRedirects("docs", OfDocs, "forcedOptions");
        Assert.NotNull((await SelectAsync(Users.Admin, [], "docs/plan"))["status"]!["redirectsDeniedReason"]);
    }

    // ---- Copying and moving

    [Fact]
    public async Task A_copy_has_everything_of_the_original_and_leads_to_the_same_place()
    {
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/team?transfer=copy&redirects=everyone", [], "docs/plan", "docs/site"));

        Assert.Equal("""{"to":"/docs/a.md","title":"The plan","listed":true}""", InConfig("team", "plan"));
        Assert.Equal("""{"to":"https://example.com/","listed":true}""", InConfig("team", "site"));
        Assert.NotNull(InConfig("docs", "plan"));
        Assert.Equal(["plan", "site"], await ListedFor(Users.Bob, "team"));
        Assert.Empty(await SelectedOf(Users.Alice));
    }

    [Fact]
    public async Task Whoever_may_not_change_the_configuration_copies_them_only_for_themselves()
    {
        string before = Tree.Snapshot();
        await AssertStatus(HttpStatusCode.Forbidden, await SendAsync(Users.Bob, "/team?transfer=copy&redirects=everyone", [], "docs/plan"));
        Assert.Equal(["docs/plan"], await SelectedOf(Users.Bob));

        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Bob, "/team?transfer=copy&redirects=me", [], "docs/plan"));

        Assert.Equal(["plan"], await ListedFor(Users.Bob, "team"));
        Assert.Empty(await ListedFor(Users.Alice, "team"));
        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task A_move_takes_them_away_where_they_were_in_either_layer()
    {
        await GiveBobHisOwnAsync();
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Bob, "/team?transfer=move&redirects=me", [], "docs/mine"));
        Assert.Equal(["plan", "site"], await ListedFor(Users.Bob, "docs"));
        Assert.Equal(["mine"], await ListedFor(Users.Bob, "team"));

        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/team?transfer=move&redirects=everyone", [], "docs/plan", "docs/site"));
        Assert.Null(InConfig("docs", "plan"));
        Assert.Null(InConfig("docs", "site"));
        Assert.NotNull(InConfig("docs", "hidden"));
        Assert.Equal(["mine", "plan", "site"], await ListedFor(Users.Bob, "team"));
    }

    [Fact]
    public async Task Entries_and_redirects_are_moved_together()
    {
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/team?transfer=move&redirects=everyone", ["docs/nested"], "docs/plan"));

        Assert.True(Directory.Exists(Tree.Physical("team/nested")));
        Assert.Null(InConfig("docs", "plan"));
        Assert.NotNull(InConfig("team", "plan"));

        // Those that are there already stay, and the redirect still comes
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/team?transfer=move&redirects=me", ["team/nested"], "docs/site"));
        Assert.True(Directory.Exists(Tree.Physical("team/nested")));
        Assert.Equal(["plan", "site"], await ListedFor(Users.Alice, "team"));
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "/team?transfer=move&redirects=me", ["team/nested"], "team/plan"));
    }

    [Theory]
    // An entry of that name
    [InlineData("""{ "plan.md": { "to": "/docs", "listed": true } }""", "plan.md", "{}")]
    // A redirect of that name, also one that isn't listed
    [InlineData("""{ "plan": { "to": "/docs", "listed": true } }""", "plan", """{ "Plan": "/docs/a.md" }""")]
    public async Task If_a_name_is_taken_nothing_is_done_with_the_entries_either(string redirects, string shortName, string ofTeam)
    {
        SetRedirects("docs", redirects);
        SetRedirects("team", ofTeam);
        string before = Tree.Snapshot();

        foreach (string forWhom in new[] { "everyone", "me" })
            foreach (string kind in new[] { "copy", "move" })
                await AssertStatus(HttpStatusCode.Conflict,
                    await SendAsync(Users.Alice, $"/team?transfer={kind}&redirects={forWhom}", ["docs/a.md"], "docs/" + shortName));

        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task What_comes_together_may_not_have_the_same_name()
    {
        SetRedirects("team", """{ "a.md": { "to": "/docs", "listed": true } }""");

        await AssertStatus(HttpStatusCode.Conflict, await SendAsync(Users.Admin, "/?transfer=copy&redirects=me", ["docs/a.md"], "team/a.md"));

        Assert.False(File.Exists(Tree.Physical("a.md")));
    }

    [Fact]
    public async Task Who_is_to_have_them_must_be_said()
    {
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "/team?transfer=copy", [], "docs/plan"));
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "/team?transfer=copy&redirects=all", [], "docs/plan"));
        Assert.Equal(["docs/plan"], await SelectedOf(Users.Alice));
    }

    [Fact]
    public async Task If_the_entries_can_not_be_moved_the_redirects_are_as_they_were()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows keeps a file that is open from being moved.");
        string? docs = Tree.ReadConfig("docs");
        await using (new FileStream(Tree.Physical("docs/nested/b.md"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            HttpResponseMessage failed = await SendAsync(Users.Alice, "/team?transfer=move&redirects=everyone", ["docs/nested"], "docs/plan");
            Assert.True((int)failed.StatusCode is 409 or 500, failed.StatusCode.ToString());
        }

        Assert.True(File.Exists(Tree.Physical("docs/nested/b.md")));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(docs!), JsonNode.Parse(Tree.ReadConfig("docs")!)));
        Assert.Null(InConfig("team", "plan"));
        Assert.Equal(["docs/plan"], await SelectedOf(Users.Alice));
    }

    // ---- Deleting and pinning

    [Fact]
    public async Task Deleting_takes_the_redirect_away_and_not_what_it_leads_to()
    {
        await GiveBobHisOwnAsync("""{ "to": "/docs", "listed": true }""");
        // His own in place of the one for everyone, which is there again without it
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Bob, "/docs?preferences", """{ "redirects": { "plan": { "to": "/team", "listed": true } } }"""));
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Bob, "/docs?transfer=delete", [], "docs/plan"));
        Assert.Equal(["plan", "site"], await ListedFor(Users.Bob, "docs"));

        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/docs?transfer=delete", ["docs/nested"], "docs/plan"));
        Assert.Equal(["site"], await ListedFor(Users.Bob, "docs"));
        Assert.True(File.Exists(Tree.Physical("docs/a.md")));
        Assert.False(Directory.Exists(Tree.Physical("docs/nested")));
    }

    [Theory]
    [InlineData("/team?transfer=move&redirects=me")]
    [InlineData("/docs?transfer=delete")]
    [InlineData("/docs?pin=me")]
    public async Task One_for_everyone_is_not_changed_without_the_permission(string address)
    {
        await GiveBobHisOwnAsync();
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.Forbidden, await SendAsync(Users.Bob, address, [], "docs/mine", "docs/plan"));

        Assert.Equal(before, Tree.Snapshot());
        Assert.Equal(["mine", "plan", "site"], await ListedFor(Users.Bob, "docs"));
        Assert.DoesNotContain("id=\"pinned-group\"", await BodyOf(await Client.GetAsync(Users.Bob, "/docs")));
    }

    [Fact]
    public async Task One_that_is_forced_can_only_be_copied()
    {
        SetRedirects("docs", OfDocs, "forcedOptions");
        string before = Tree.Snapshot();
        foreach (string address in new[] { "/team?transfer=move&redirects=me", "/docs?transfer=delete", "/docs?pin=me" })
            await AssertStatus(HttpStatusCode.Conflict, await SendAsync(Users.Admin, address, [], "docs/plan"));
        Assert.Equal(before, Tree.Snapshot());

        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/team?transfer=copy&redirects=everyone", [], "docs/plan"));
        Assert.NotNull(InConfig("team", "plan"));
    }

    [Fact]
    public async Task Pinning_changes_the_redirect_itself_and_the_entries_for_whom_it_says()
    {
        JsonNode alone = await SelectAsync(Users.Alice, [], "docs/plan");
        Assert.True((bool)alone["status"]!["pin"]!["onlyRedirects"]!);
        Assert.False((bool)alone["status"]!["pin"]!["forEveryone"]!);

        await AssertStatus(HttpStatusCode.NoContent, await SendAsync(Users.Alice, "/docs?pin=me", ["docs/a.md"], "docs/plan"));
        Assert.Contains("\"pinned\":true", InConfig("docs", "plan"));
        string bobs = await BodyOf(await Client.GetAsync(Users.Bob, "/docs"));
        Assert.Contains("id=\"pinned-group\"", bobs);
        Assert.DoesNotContain("data-path=\"docs/a.md\"", bobs[bobs.IndexOf("id=\"pinned-group\"", StringComparison.Ordinal)..bobs.IndexOf("</table>", StringComparison.Ordinal)]);

        await AssertStatus(HttpStatusCode.NoContent, await SendAsync(Users.Alice, "/docs?unpin=me", ["docs/a.md"], "docs/plan", "docs/site"));
        Assert.Equal("""{"to":"a.md","title":"The plan","listed":true}""", InConfig("docs", "plan"));

        await GiveBobHisOwnAsync();
        await AssertStatus(HttpStatusCode.NoContent, await SendAsync(Users.Bob, "/docs?pin=me", [], "docs/mine"));
        Assert.Contains("id=\"pinned-group\"", await BodyOf(await Client.GetAsync(Users.Bob, "/docs")));
        Assert.DoesNotContain("id=\"pinned-group\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
    }

    [Theory]
    [InlineData("/team?transfer=copy&redirects=me")]
    [InlineData("/docs?transfer=delete")]
    [InlineData("/docs?pin=me")]
    public async Task One_that_is_of_another_layer_or_gone_by_now_is_not_what_was_selected(string address)
    {
        long version = (long)(await SelectAsync(Users.Alice, [], "docs/plan"))["version"]!;
        // Now she has her own of that name
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "redirects": { "plan": { "to": "/team", "listed": true } } }"""));
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.Conflict, await Client.PostJsonAsync(Users.Alice, address, new { version }));

        SetRedirects("docs", "{}");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", "{}"));
        version = (long)JsonNode.Parse(await BodyOf(await Client.GetAsync(Users.Alice, "/?selection")))!["version"]!;
        await AssertStatus(HttpStatusCode.Conflict, await Client.PostJsonAsync(Users.Alice, address, new { version }));
        Assert.NotEqual(before, Tree.Snapshot());
    }

    [Fact]
    public async Task What_two_do_at_the_same_time_with_the_same_directories_all_gets_done()
    {
        SetRedirects("team", """{ "back": { "to": "/", "listed": true } }""");
        _ = Tree.File("team/t.md", "t");
        long alices = (long)(await SelectAsync(Users.Alice, ["docs/a.md"], "docs/plan"))["version"]!;
        long admins = (long)(await SelectAsync(Users.Admin, ["team/t.md"], "team/back"))["version"]!;

        HttpResponseMessage[] answers = await Task.WhenAll(
            Client.PostJsonAsync(Users.Alice, "/team?transfer=move&redirects=everyone", new { version = alices }),
            Client.PostJsonAsync(Users.Admin, "/docs?transfer=move&redirects=everyone", new { version = admins })).WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

        foreach (HttpResponseMessage answer in answers)
            await AssertStatus(HttpStatusCode.OK, answer);
        Assert.Equal(["plan"], await ListedFor(Users.Bob, "team"));
        Assert.Equal(["back", "site"], await ListedFor(Users.Bob, "docs"));
        Assert.True(File.Exists(Tree.Physical("team/a.md")) && File.Exists(Tree.Physical("docs/t.md")));
    }

    [Fact]
    public async Task One_in_a_directory_that_is_selected_too_goes_with_it()
    {
        _ = Tree.Dir("docs/box");
        SetRedirects("docs/box", """{ "in": { "to": "../a.md", "listed": true } }""");

        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Admin, "/team?transfer=move&redirects=everyone", ["docs/box"], "docs/box/in"));
        Assert.NotNull(InConfig("team/box", "in"));
        Assert.Null(InConfig("team", "in"));

        // Only an admin's move takes the configuration along. For others the redirect would be lost, so it comes like any other.
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/docs?transfer=move&redirects=everyone", ["team/box"], "team/box/in"));
        Assert.True(Directory.Exists(Tree.Physical("docs/box")));
        Assert.Equal("""{"to":"/team/a.md","listed":true}""", InConfig("docs", "in"));

        SetRedirects("docs/box", """{ "in": { "to": "../a.md", "listed": true } }""");
        await AssertStatus(HttpStatusCode.OK, await SendAsync(Users.Alice, "/team?transfer=delete", ["docs/box"], "docs/box/in"));
        Assert.False(Directory.Exists(Tree.Physical("docs/box")));
        Assert.NotNull(InConfig("docs", "in"));
    }
}
