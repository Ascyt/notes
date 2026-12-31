using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Notes.Tests.Integration.Runner;

namespace Notes.Tests.Integration.Markdown;

/// <summary>
/// The titles of files whose headings have references in them (docs/preferences/listing.md, Titles): shown, found and ordered by what the
/// references show to who looks.
/// </summary>
public sealed partial class ShownTitleTests : IntegrationTest
{
    public ShownTitleTests(NotesAppFactory app) : base(app)
    {
        Tree.File("people/john.md", "# John Doe\n");
        Tree.File("people/city.md", "Vienna\n");
        Tree.File("vault/secret.md", "# Secret name\n");
        Tree.Keywords("people", Cfg.Keywords("", ("john.md", """{ "name": "@john" }"""), ("city.md", """{ "name": "@city", "type": "inplace" }""")));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/people\" }]"));
        Tree.File("docs/call.md", "# Call @john$title in @city\n");
        Tree.File("docs/hidden.md", "# About /vault/secret.md$title\n");
    }

    [GeneratedRegex("""key-held-text="(?<name>[^"]*)">(?<title>[^<]*)</a>""")]
    private static partial Regex ListedTitle();

    private async Task<Dictionary<string, string>> ListedAsync(TestUser user, string address = "/docs")
        => ListedTitle().Matches(await BodyOf(await Client.GetAsync(user, address)))
            .ToDictionary(match => match.Groups["name"].Value, match => WebUtility.HtmlDecode(match.Groups["title"].Value));

    private async Task<string> TabOf(TestUser user, string address)
        => Regex.Match(await BodyOf(await Client.GetAsync(user, address)), "<title>(.*?)</title>").Groups[1].Value;

    [Fact]
    public async Task A_listing_a_tab_and_the_preferences_show_what_the_references_show()
    {
        Assert.Equal("Call John Doe in Vienna", (await ListedAsync(Users.Alice))["call.md"]);
        Assert.StartsWith("Call John Doe in Vienna ", await TabOf(Users.Alice, "/docs/call.md"));
        Assert.StartsWith("Editing: Call John Doe in Vienna ", await TabOf(Users.Alice, "/docs/call.md?edit"));
        Assert.Contains("Call John Doe in Vienna", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/call.md?preferences")));
    }

    [Fact]
    public async Task Everyone_sees_only_what_they_may_open()
    {
        // (One after the other: nothing that was made for one of them is shown to the other)
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal("About /vault/secret.md$title", (await ListedAsync(Users.Alice))["hidden.md"]);
            Assert.StartsWith("About /vault/secret.md$title ", await TabOf(Users.Alice, "/docs/hidden.md"));
            Assert.Equal("About Secret name", (await ListedAsync(Users.Admin))["hidden.md"]);
            Assert.StartsWith("About Secret name ", await TabOf(Users.Admin, "/docs/hidden.md"));
        }
        // Nor can it be found out by typing
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(Users.Alice, "/docs?runner=secret%20na")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(Users.Admin, "/docs?runner=secret%20na")).StatusCode);
    }

    [Fact]
    public async Task The_runner_finds_an_entry_by_it()
    {
        RunnerAnswer answer = await RunnerAnswer.ReadAsync(await Client.GetAsync(Users.Alice, "/docs?runner=doe%20in%20vie"), Cancellation);
        Assert.Equal(("/docs/call.md", "Call John Doe in Vienna"), (answer.Address, answer.Results[0].ShownName));
    }

    [Fact]
    public async Task A_listing_is_ordered_by_it()
    {
        Tree.File("docs/sorted/one.md", "# @city\n"); // Vienna
        Tree.File("docs/sorted/two.md", "# Alpha\n");
        Tree.File("docs/sorted/three.md", "# Zulu\n");
        Assert.Equal(["Alpha", "Vienna", "Zulu"], (await ListedAsync(Users.Alice, "/docs/sorted?ordering.by=title&ordering.direction=asc")).Values);
    }

    [Fact]
    public async Task A_title_that_is_set_is_the_text_it_is()
    {
        Tree.File("docs/set.md", "# Heading\n");
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["files"] = new JsonArray(JsonNode.Parse("""{ "name": "set.md", "options": { "title": "Ask @city" } }"""));
        Tree.Config("docs", config.ToJsonString());
        Assert.Equal("Ask @city", (await ListedAsync(Users.Alice))["set.md"]);
    }

    [Fact]
    public async Task What_a_title_shows_follows_what_it_mentions()
    {
        Assert.Equal("Call John Doe in Vienna", (await ListedAsync(Users.Alice))["call.md"]);
        Tree.File("people/city.md", "Graz\n");
        Assert.Equal("Call John Doe in Graz", (await ListedAsync(Users.Alice))["call.md"]);
    }
}
