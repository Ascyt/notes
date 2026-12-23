using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>Keywords in files: what they show, and to whom (security specification, References).</summary>
public sealed class KeywordTests(NotesAppFactory app) : PasswordTest(app)
{
    private void Config(string directory, string settings = "", params (string Name, string More)[] files)
        => Tree.Config(directory, $$"""
            { "version": "{{Cfg.Version}}", "gitignore": false, {{(settings == "" ? "" : settings + ",")}}
              "files": [{{string.Join(',', files.Select(file => $"{{ \"name\": \"{file.Name}\", {file.More} }}"))}}] }
            """);

    private static string Keyword(string name, string more = "") => $"\"keywords\": [{{ \"name\": \"{name}\"{more} }}]";

    /// <summary>What the file shows, without where its blocks are written.</summary>
    private async Task<string> ShownAsync(string markdown, TestUser? user = null, string page = "docs/page.md")
    {
        _ = Tree.File(page, markdown);
        string body = await BodyOf(await Client.GetAsync(user ?? Users.Alice, "/" + page));
        string preview = Regex.Match(body, "<article id=\"markdown-preview\"[^>]*>(.*?)</article>", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Replace(preview, " data-(source|inplace)-[a-z]+=\"[^\"]*\"|<!--block-->", "").Trim();
    }

    private static string Card(string address, string text) => $"<a href=\"{address}\" class=\"reference\">{text}</a>";
    private static string Link(string address, string text) => $"<a href=\"{address}\">{text}</a>";
    private static string Red(string text) => $"<span class=\"reference-not-found\">{text}</span>";

    [Fact]
    public async Task A_keyword_shows_the_entry_it_is_of()
    {
        Tree.File("people/john.md", "# John\n\n## Phone\n\n123");
        Config("people", "\"keywordDefault\": { \"namePrefix\": \"@\" }, " + Keyword("people"), ("john.md", Keyword("john")));
        Config("docs", "\"useKeywordsFrom\": [{ \"path\": \"../people\" }]");

        Assert.Equal($"<p>Ask {Card("/people/john.md", "@john")}, {Card("/people/john.md#phone", "@john#phone")}, {Link("/people", "people")} "
            + $"or {Link("/people/john.md", "@john")}. Call 123!</p>", await ShownAsync("Ask @john, @john#phone, people or @john:link. Call <@john#phone:inplace>!"));
        Assert.Contains(Red("@john#fax:inplace"), await ShownAsync("a @john#fax:inplace"));

        // Not taken in there
        Assert.Equal("<p>@john</p>", await ShownAsync("@john", page: "team/page.md"));
    }

    [Fact]
    public async Task The_type_and_the_rest_are_as_the_configuration_says()
    {
        Tree.File("docs/price.md", "12 €\n");
        Tree.File("docs/unit.md", "kg");
        Config("docs", "", ("price.md", Keyword("PRICE", ", \"type\": \"inplace\"")), ("unit.md", Keyword("unit", ", \"type\": \"inplace\", \"includeWhitespace\": false")),
            ("a.md", Keyword("first", ", \"type\": \"link\", \"title\": \"The first\"")), ("page.md", Keyword("tagged", ", \"requireExplicitTag\": true")));

        Assert.Equal("<p>It costs 12 €, not 12 €.</p>", await ShownAsync("It costs PRICE, not <PRICE>."));
        Assert.Equal($"<p>5kgand{Card("/docs/unit.md", "unit")}more</p>", await ShownAsync("5 unit and unit:default more"));
        Assert.Equal($"<p>{Link("/docs/a.md", "The first")}, {Link("/docs/a.md", "text")}</p>", await ShownAsync("first, [text](first)"));
        Assert.Equal($"<p>tagged {Card("/docs/page.md", "tagged")}</p>", await ShownAsync("tagged <tagged>"));
    }

    [Fact]
    public async Task The_keywords_of_a_text_that_is_put_in_place_are_those_of_its_own_directory()
    {
        Tree.File("team/part.md", "own: who");
        Config("team", "", ("plan.md", Keyword("who")), ("part.md", Keyword("part")));
        Config("docs", "", ("a.md", Keyword("who")));

        Assert.Equal($"<p>own: {Card("/team/plan.md", "who")}<br />\n{Card("/docs/a.md", "who")} part</p>", await ShownAsync("../team/part.md:inplace\nwho part"));
    }

    [Fact]
    public async Task What_is_shown_depends_on_who_reads()
    {
        Tree.File("mixed/open.md", "open");
        Tree.File("mixed/closed.md", "closed text");
        Tree.Config("mixed", new JsonObject
        {
            ["version"] = Cfg.Version, ["gitignore"] = false, ["perms"] = Cfg.Perms(),
            ["files"] = new JsonArray(
                new JsonObject { ["name"] = "open.md", ["perms"] = Cfg.Perms(), ["keywords"] = new JsonArray(new JsonObject { ["name"] = "both" }) },
                new JsonObject
                {
                    ["name"] = "closed.md", ["perms"] = Cfg.Perms(rwDeny: ["u:alice"]),
                    ["keywords"] = new JsonArray(new JsonObject { ["name"] = "both" }, new JsonObject { ["name"] = "_closed_", ["title"] = "Secret title", ["type"] = "inplace" })
                })
        }.ToJsonString());
        const string Text = "a both and _closed_";

        // Read by both in turn: neither gets what was made for the other
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal($"<p>a {Card("/mixed/open.md", "both")} and <em>closed</em></p>", await ShownAsync(Text, page: "mixed/page.md"));
            Assert.Equal($"<p>a {Red("both")} and closed text</p>", await ShownAsync(Text, Users.Admin, "mixed/page.md"));
        }
    }

    [Fact]
    public async Task One_that_a_password_locks_is_a_link_and_tells_nothing_else()
    {
        JsonObject safe = JsonNode.Parse(Tree.ReadConfig("safe")!)!.AsObject();
        safe["files"]![0]!["keywords"] = new JsonArray(new JsonObject { ["name"] = "@safe", ["title"] = "Secret title", ["type"] = "inplace" });
        Tree.Config("safe", safe.ToJsonString());
        Config("docs", "\"useKeywordsFrom\": [{ \"path\": \"/safe\" }]");

        Assert.Equal($"<p>{Link("/safe/inside.md", "@safe")}</p>", await ShownAsync("@safe"));
        string unlocked = await BodyOf(await GetWithPasswordAsync(Users.Alice, "/docs/page.md", SafePassword));
        Assert.Contains("secret text", unlocked);
    }

    [Fact]
    public async Task Saving_only_takes_directories_that_can_be_opened()
    {
        async Task<string> SaveAsync(string path, HttpStatusCode expected, TestUser? user = null)
        {
            HttpResponseMessage response = await Client.PostAsync(user ?? Users.Admin, "/docs?config", $$"""
                { "version": "{{Cfg.Version}}", "gitignore": false, "useKeywordsFrom": [{ "path": "." }, { "path": "{{path}}" }], "files": [] }
                """);
            await AssertStatus(expected, response);
            return await BodyOf(response);
        }

        _ = await SaveAsync("../team", HttpStatusCode.OK);
        string missing = await SaveAsync("/missing", HttpStatusCode.BadRequest);
        Assert.Contains("useKeywordsFrom[1].path", missing);
        _ = await SaveAsync("../../above", HttpStatusCode.BadRequest);
        _ = await SaveAsync("/readme.md", HttpStatusCode.BadRequest);
        // Locked, also for admins, with the same answer
        Assert.Equal(missing, (await SaveAsync("/safe", HttpStatusCode.BadRequest)).Replace("/safe", "/missing"));
        // What is there already keeps nobody from saving the rest
        Tree.Config("docs", $$"""{ "version": "{{Cfg.Version}}", "gitignore": false, "useKeywordsFrom": [{ "path": "/safe" }], "files": [] }""");
        _ = await SaveAsync("/safe", HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_keyword_goes_along_when_its_file_is_renamed()
    {
        Config("docs", "", ("a.md", Keyword("first")));
        Assert.Equal($"<p>{Card("/docs/a.md", "first")}</p>", await ShownAsync("first"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md?rename=b.md", ""));

        Assert.Equal($"<p>{Card("/docs/b.md", "first")}</p>", await ShownAsync("first"));
    }
}
