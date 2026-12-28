using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Notes.Features.Preferences.Options;

namespace Notes.Tests.Integration.Entries;

/// <summary>
/// Creating a redirect (<c>?create=redirect</c>, docs/usage/organizing.md, Creating something else): who may do it for whom, what is refused, and
/// what is written. Alice may change the configuration of /docs, Bob may only read there.
/// </summary>
public sealed class CreateRedirectTests : IntegrationTest
{
    public CreateRedirectTests(NotesAppFactory app) : base(app)
        => Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));

    private Task<HttpResponseMessage> CreateAsync(TestUser user, string shortName, string to, bool onlyForMe = false, string address = "/docs")
        => Client.PostJsonAsync(user, address + "?create=redirect", new { shortName, to, onlyForMe });

    private async Task<HttpStatusCode> StatusOfAsync(TestUser user, string address) => (await Client.GetAsync(user, address)).StatusCode;

    private async Task<bool> IsListedAsync(TestUser user, string shortName)
        => (await BodyOf(await Client.GetAsync(user, "/docs"))).Contains($">{shortName}</a>");

    [Fact]
    public async Task One_for_everyone_is_listed_and_followed_for_everyone()
    {
        await AssertStatus(HttpStatusCode.NoContent, await CreateAsync(Users.Alice, "plan", "a.md"));

        foreach (TestUser user in new[] { Users.Alice, Users.Bob })
        {
            Assert.True(await IsListedAsync(user, "plan"));
            Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(user, "/docs/plan"));
        }
        JsonNode? redirect = JsonNode.Parse(Tree.ReadConfig("docs")!, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })
            ?["options"]?["redirects"]?["plan"];
        Assert.Equal("""{"to":"a.md","listed":true}""", redirect?.ToJsonString());
    }

    [Fact]
    public async Task One_only_for_the_user_changes_no_configuration_and_keeps_their_other_preferences()
    {
        string? before = Tree.ReadConfig("docs");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Bob, "/docs?preferences", """{ "zoom": 120, "redirects": { "old": "/team" } }"""));

        await AssertStatus(HttpStatusCode.NoContent, await CreateAsync(Users.Bob, "mine", "/docs/a.md", onlyForMe: true));

        Assert.True(await IsListedAsync(Users.Bob, "mine"));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(Users.Bob, "/docs/mine"));
        Assert.False(await IsListedAsync(Users.Alice, "mine"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(Users.Alice, "/docs/mine"));
        Assert.Equal(before, Tree.ReadConfig("docs"));
        string preferences = await BodyOf(await Client.GetAsync(Users.Bob, "/docs?preferences"));
        Assert.Contains("\\u0022zoom\\u0022: 120", preferences);
        Assert.Contains("\\u0022old\\u0022", preferences);
    }

    [Fact]
    public async Task One_for_everyone_is_refused_without_the_permission_and_not_saved_for_the_user_instead()
    {
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Bob, "plan", "a.md"));

        Assert.False(await IsListedAsync(Users.Bob, "plan"));
    }

    [Fact]
    public async Task It_needs_a_login_a_directory_that_can_be_opened_and_the_token()
    {
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Anonymous, "plan", "a.md", onlyForMe: true));
        // (/vault is known to Alice, but not what is in it)
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Alice, "plan", "/docs", onlyForMe: true, address: "/vault"));
        Assert.Equal(await StatusOfAsync(Users.Alice, "/mixed/closed/not-there"),
            (await CreateAsync(Users.Alice, "plan", "/docs", onlyForMe: true, address: "/mixed/closed/not-there")).StatusCode);
        await AssertStatus(HttpStatusCode.BadRequest,
            await Client.PostJsonAsync(Users.Alice, "/docs?create=redirect", new { shortName = "plan", to = "a.md", onlyForMe = true }, antiforgery: false));
        Assert.False(await IsListedAsync(Users.Alice, "plan"));
    }

    [Theory]
    // No name a new entry may have
    [InlineData("", "a.md")]
    [InlineData("a/b", "a.md")]
    [InlineData("..", "a.md")]
    [InlineData("nul", "a.md")]
    [InlineData("a\u202eb", "a.md")]
    // An entry, in any case
    [InlineData("A.MD", "nested")]
    // No target
    [InlineData("x", "")]
    [InlineData("x", "javascript:alert(1)")]
    [InlineData("x", "https://example.com/a b")]
    [InlineData("x", "../../..")]
    [InlineData("x", "/_/Account")]
    public async Task What_saving_refuses_is_refused_for_everyone_and_for_oneself(string shortName, string to)
    {
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.BadRequest, await CreateAsync(Users.Alice, shortName, to));
        await AssertStatus(HttpStatusCode.BadRequest, await CreateAsync(Users.Alice, shortName, to, onlyForMe: true));

        Assert.Equal(before, Tree.Snapshot());
    }

    [Theory]
    [InlineData("""{ "shortName": "x", "to": "a.md" }""")]
    [InlineData("""{ "shortName": null, "to": "a.md", "onlyForMe": true }""")]
    [InlineData("""{ "shortName": "x", "to": "a.md", "onlyForMe": null }""")]
    [InlineData("""{ "shortName": "x", "to": ["a.md"], "onlyForMe": true }""")]
    [InlineData("""{ "shortName": "\ud800", "to": "a.md", "onlyForMe": true }""")]
    [InlineData("null")]
    [InlineData("{")]
    public async Task Any_other_body_is_refused(string json)
        => await AssertStatus(HttpStatusCode.BadRequest, await Client.SendAsync(Users.Alice, HttpMethod.Post, "/docs?create=redirect",
            new StringContent(json, Encoding.UTF8, "application/json")));

    [Fact]
    public async Task A_short_name_that_leads_somewhere_already_is_refused_whichever_layer_it_is_from()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs")!)!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "unlisted": "a.md" } }""");
        config["forcedOptions"] = JsonNode.Parse("""{ "redirects": { "forced": "a.md" } }""");
        Tree.Config("docs", config.ToJsonString());
        await AssertStatus(HttpStatusCode.NoContent, await CreateAsync(Users.Alice, "mine", "nested", onlyForMe: true));

        foreach (string taken in new[] { "Unlisted", "forced", "mine" })
            foreach (bool onlyForMe in new[] { true, false })
                await AssertStatus(HttpStatusCode.BadRequest, await CreateAsync(Users.Alice, taken, "nested", onlyForMe));
        // (What only Alice has is nothing that Bob is told of)
        await AssertStatus(HttpStatusCode.NoContent, await CreateAsync(Users.Bob, "mine", "a.md", onlyForMe: true));
    }

    [Fact]
    public async Task A_name_that_was_only_taken_away_can_be_given_again()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs")!)!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "Plan": null, "other": "a.md" } }""");
        Tree.Config("docs", config.ToJsonString());

        await AssertStatus(HttpStatusCode.NoContent, await CreateAsync(Users.Alice, "plan", "a.md"));

        Assert.True(await IsListedAsync(Users.Bob, "plan"));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(Users.Bob, "/docs/other"));
    }

    [Fact]
    public async Task No_more_than_a_block_may_have_are_added()
    {
        string redirects = "{ \"redirects\": {" + string.Join(",", Enumerable.Range(0, RedirectTargets.MaxPerBlock).Select(i => $"\"r{i}\": \"a.md\"")) + "} }";
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs")!)!.AsObject();
        config["options"] = JsonNode.Parse(redirects);
        Tree.Config("docs", config.ToJsonString());
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Bob, "/team?preferences", "{}"));

        await AssertStatus(HttpStatusCode.BadRequest, await CreateAsync(Users.Alice, "one-more", "a.md"));

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(Users.Bob, "/docs/r1"));
    }

    [Fact]
    public async Task Several_at_the_same_time_are_all_kept()
    {
        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(i => CreateAsync(Users.Alice, "r" + i, "a.md", onlyForMe: i % 2 == 0)));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode));
        for (int i = 0; i < answers.Length; i++)
            Assert.True(await IsListedAsync(Users.Alice, "r" + i), "r" + i);
    }

    [Fact]
    public async Task An_invalid_configuration_is_left_as_it_is()
    {
        await AssertStatus(HttpStatusCode.Conflict, await CreateAsync(Users.Admin, "plan", "/docs", address: "/broken"));

        Assert.Equal("{ this is not json", Tree.ReadConfig("broken"));
    }

    [Fact]
    public async Task The_root_can_have_one_too()
    {
        await AssertStatus(HttpStatusCode.NoContent, await CreateAsync(Users.Admin, "d", "/docs", address: "/"));

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(Users.Bob, "/d/a.md"));
        // (No way to take the address of a page of the app)
        await AssertStatus(HttpStatusCode.BadRequest, await CreateAsync(Users.Admin, "_", "/docs", address: "/"));
    }
}
