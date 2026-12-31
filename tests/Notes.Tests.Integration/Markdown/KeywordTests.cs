using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Keywords;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>Keywords in files: what they show, and to whom (security specification, References).</summary>
public sealed class KeywordTests(NotesAppFactory app) : PasswordTest(app)
{
    private void Keywords(string directory, string settings = "", params (string Name, string Keywords)[] files)
        => Tree.Keywords(directory, Cfg.Keywords(settings, files));

    private static string Keyword(string name, string more = "") => $"{{ \"name\": \"{name}\"{more} }}";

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
    /// <summary>One to an entry that has a card, which it shows as well.</summary>
    private static string LinkWithCard(string address, string text) => $"<a href=\"{address}\" data-card=\"true\">{text}</a>";
    private static string Red(string text) => $"<span class=\"reference-not-found\">{text}</span>";

    [Fact]
    public async Task A_keyword_shows_the_entry_it_is_of()
    {
        Tree.File("people/john.md", "# John\n\n## Phone\n\n123");
        Keywords("people", "\"default\": { \"namePrefix\": \"@\" }, \"keywords\": [" + Keyword("people") + "]", ("john.md", Keyword("john")));
        Keywords("docs", "\"includeFrom\": [{ \"path\": \"../people\" }]");

        Assert.Equal($"<p>Ask {Card("/people/john.md", "@john")}, {Card("/people/john.md#phone", "@john#phone")}, {Card("/people", "people")} "
            + $"or {LinkWithCard("/people/john.md", "@john")}. Call 123!</p>", await ShownAsync("Ask @john, @john#phone, people or @john:link. Call <@john#phone:inplace>!"));
        Assert.Contains(Red("@john#fax:inplace"), await ShownAsync("a @john#fax:inplace"));

        // Not taken in there
        Assert.Equal("<p>@john</p>", await ShownAsync("@john", page: "team/page.md"));
    }

    [Fact]
    public async Task The_type_and_the_rest_are_as_it_is_set()
    {
        Tree.File("docs/price.md", "12 €\n");
        Tree.File("docs/unit.md", "kg");
        Tree.File("docs/b.md", "b");
        Keywords("docs", "", ("price.md", Keyword("PRICE", ", \"type\": \"inplace\"")), ("unit.md", Keyword("unit", ", \"type\": \"inplace\", \"includeWhitespace\": false")),
            ("a.md", Keyword("first", ", \"type\": \"link\", \"title\": \"The first\"")), ("b.md", Keyword("tagged", ", \"requireExplicitTag\": true")));

        Assert.Equal("<p>It costs 12 €, not 12 €.</p>", await ShownAsync("It costs PRICE, not <PRICE>."));
        Assert.Equal($"<p>5kgand{Card("/docs/unit.md", "unit")}more</p>", await ShownAsync("5 unit and unit:default more"));
        Assert.Equal($"<p>{LinkWithCard("/docs/a.md", "The first")}, {LinkWithCard("/docs/a.md", "text")}</p>", await ShownAsync("first, [text](first)"));
        Assert.Equal($"<p>tagged {Card("/docs/b.md", "tagged")}</p>", await ShownAsync("tagged <tagged>"));
    }

    [Fact]
    public async Task A_backslash_makes_it_text_and_is_left_out_whether_or_not_the_keyword_counts()
    {
        Tree.File("docs/b.md", "b");
        Keywords("docs", "\"includeFrom\": [{ \"path\": \".\" }, { \"path\": \"/vault\" }]", ("b.md", Keyword("garden")), ("page.md", Keyword("own")));
        Keywords("vault", "", ("secret.md", Keyword("hidden")));

        // (Alone, and with others)
        Assert.Equal("<p>garden</p>", await ShownAsync("\\garden"));
        Assert.Equal($"<p>garden, {Card("/docs/b.md", "garden")}, <a href=\"garden\">x</a></p>", await ShownAsync("\\garden, garden, [x](\\garden)"));
        Assert.Equal($"<p>\\{Card("/docs/b.md", "garden")}</p>", await ShownAsync("\\\\garden"));
        // So nothing is told of one that leads nowhere for the reader
        Assert.Equal("<p>own hidden nothing</p>", await ShownAsync("\\own \\hidden \\nothing"));
        Assert.Equal("<p>own hidden nothing</p>", await ShownAsync("\\own \\hidden \\nothing", Users.Admin));
    }

    [Fact]
    public async Task A_color_is_that_of_the_link_or_card_but_not_of_what_is_put_in_place()
    {
        Tree.File("docs/price.md", "12 €\n");
        Tree.File("docs/b.md", "b");
        Keywords("docs", "\"default\": { \"previewColor\": \"#c2185b\" }", ("price.md", Keyword("PRICE", ", \"type\": \"inplace\"")),
            ("a.md", Keyword("first")), ("b.md", Keyword("plain", ", \"previewColor\": null")));

        string style = Regex.Match(await ShownAsync("PRICE:link"), " style=\"[^\"]*\"").Value;
        Assert.Contains("#c2185b", style);
        Assert.Equal($"<p>12 €, <a href=\"/docs/a.md\"{style} class=\"reference reference-colored\">first</a>, {Card("/docs/b.md", "plain")}</p>",
            await ShownAsync("PRICE, first, plain"));
    }

    [Fact]
    public async Task What_is_put_in_place_can_have_a_color_of_its_own()
    {
        Tree.File("docs/price.md", "12 *€*\n");
        Tree.File("docs/blocks.md", "- one\n- two\n\n```\ncode\n```\n");
        Tree.File("docs/outer.md", "from PRICE on");
        Keywords("docs", "", ("price.md", Keyword("PRICE", ", \"type\": \"inplace\", \"color\": \"#c2185b\"")),
            ("blocks.md", Keyword("BLOCKS", ", \"type\": \"inplace\", \"inplaceColor\": \"#1a7f37\"")),
            ("outer.md", Keyword("OUTER", ", \"type\": \"inplace\", \"inplaceColor\": \"#1a7f37\"")));
        static string Colored(string html) => Regex.Replace(html, "<span style=\"--on-light:([^;]*);[^\"]*\" class=\"reference-colored\">", "<$1>")
            .Replace("</span>", "</>");

        Assert.Equal("<p>It costs <#c2185b>12 <em>€</em></>, <strong>not <#c2185b>12 <em>€</em></></strong>.</p>",
            Colored(await ShownAsync("It costs PRICE, **not <PRICE>**.")));
        // The color of what is inside counts there
        Assert.Equal("<p>a <#1a7f37>from <#c2185b>12 <em>€</em></> on</> b</p>", Colored(await ShownAsync("a OUTER b")));
        string blocks = await ShownAsync("a\n\nBLOCKS\n\nb");
        Assert.Matches("<ul [^>]*reference-colored", blocks);
        Assert.Matches("<div [^>]*reference-colored[^>]*>\\s*<pre", blocks);
        Assert.Equal(2, Regex.Count(blocks, "reference-colored"));
        // What is only text about the entry has it too, but not what stays a link
        Assert.Contains("<#c2185b>price", Colored(await ShownAsync("PRICE$name")));
    }

    [Fact]
    public async Task The_keywords_of_a_text_that_is_put_in_place_are_those_of_its_own_directory()
    {
        Tree.File("team/part.md", "own: who");
        Keywords("team", "", ("plan.md", Keyword("who")), ("part.md", Keyword("part")));
        Keywords("docs", "", ("a.md", Keyword("who")));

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
                new JsonObject { ["name"] = "open.md", ["perms"] = Cfg.Perms() },
                new JsonObject { ["name"] = "closed.md", ["perms"] = Cfg.Perms(rwDeny: ["u:alice"]) })
        }.ToJsonString());
        Keywords("mixed", "", ("open.md", Keyword("both")),
            ("closed.md", Keyword("both") + ", " + Keyword("_closed_", ", \"title\": \"Secret title\", \"type\": \"inplace\"")));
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
        Keywords("safe", "", ("inside.md", Keyword("@safe", ", \"title\": \"Secret title\", \"type\": \"inplace\", \"previewColor\": \"#c2185b\"")));
        Keywords("docs", "\"includeFrom\": [{ \"path\": \"/safe\" }]");

        Assert.Equal($"<p>{Link("/safe/inside.md", "@safe")}</p>", await ShownAsync("@safe"));
        string unlocked = await BodyOf(await GetWithPasswordAsync(Users.Alice, "/docs/page.md", SafePassword));
        Assert.Contains("secret text", unlocked);
    }

    [Fact]
    public void Only_directories_that_can_be_opened_may_be_added()
    {
        KeywordSources sources = App.Services.GetRequiredService<KeywordSources>();
        DirectoryKeywords From(string path) => DirectoryKeywords.None with { IncludeFrom = [new KeywordSource(".", false), new KeywordSource(path, false)] };
        IReadOnlyList<string> ProblemsOf(string path, DirectoryKeywords? before = null)
            => sources.ProblemsOf(Users.Admin.ToPrincipal(), "docs", From(path), before);

        Assert.Empty(ProblemsOf("../team"));
        string missing = Assert.Single(ProblemsOf("/missing"));
        Assert.StartsWith("includeFrom[1].path", missing);
        Assert.Single(ProblemsOf("../../above"));
        Assert.Single(ProblemsOf("/readme.md"));
        // Locked, also for admins, with the same answer
        Assert.Equal(missing, Assert.Single(ProblemsOf("/safe")).Replace("/safe", "/missing"));
        // What is there already keeps nobody from saving the rest
        Assert.Empty(ProblemsOf("/safe", From("/safe")));
    }

    /// <summary>The configuration used to have them (2.5.0): saving such a text would lose them without a word.</summary>
    [Fact]
    public async Task An_old_configuration_with_keywords_cant_be_pasted_into_the_editor()
    {
        HttpResponseMessage response = await Client.PostAsync(Users.Admin, "/docs?config",
            """{ "version": "2.5.0", "gitignore": false, "keywords": [{ "name": "x" }], "files": [] }""");

        await AssertStatus(HttpStatusCode.BadRequest, response);
        Assert.Contains(".keywords.json", await BodyOf(response));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?config",
            """{ "version": "2.5.0", "gitignore": false, "keywords": [], "files": [] }"""));
    }

    [Fact]
    public async Task A_keyword_goes_along_when_its_file_is_renamed()
    {
        Keywords("docs", "", ("a.md", Keyword("first")));
        Assert.Equal($"<p>{Card("/docs/a.md", "first")}</p>", await ShownAsync("first"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md?rename=b.md", ""));

        Assert.Equal($"<p>{Card("/docs/b.md", "first")}</p>", await ShownAsync("first"));
    }
}
