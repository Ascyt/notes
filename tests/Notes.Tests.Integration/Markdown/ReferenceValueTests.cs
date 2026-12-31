using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notes.Features.Markdown.References.InEditor;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>References that show the value of a field or something about the entry (docs/usage/references.md), and to whom.</summary>
public sealed class ReferenceValueTests : PasswordTest
{
    public ReferenceValueTests(NotesAppFactory app) : base(app)
    {
        Tree.File("people/john.md", "# John *Doe*\n\nphone:: +43 **660** 123\npets:: Rex\npets:: `Tom`\nabout::\ntwo\n\nparts\n::\nempty::\n\n## Home\n\nVienna\n");
        Tree.Keywords("people", Cfg.Keywords("", ("john.md", """{ "name": "@john" }, { "name": "@titled", "title": "Johnny", "type": "link" }, { "name": "@text", "type": "inplace" }""")));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/people\" }, { \"path\": \"/safe\" }, { \"path\": \"/vault\" }]"));
    }

    private async Task<string> ShownAsync(string markdown, TestUser? user = null, string query = "")
    {
        _ = Tree.File("docs/page.md", markdown);
        string body = await BodyOf(await Client.GetAsync(user ?? Users.Alice, "/docs/page.md" + query));
        string preview = Regex.Match(body, "<article id=\"markdown-preview\"[^>]*>(.*?)</article>", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Replace(preview, " data-(source|inplace)-[a-z]+=\"[^\"]*\"|<!--block-->", "").Replace("<p>", "").Replace("</p>", "").Trim();
    }

    private static string Card(string address, string text) => $"<a href=\"{address}\" class=\"reference\">{text}</a>";
    private static string Link(string address, string text) => $"<a href=\"{address}\">{text}</a>";
    /// <summary>One to an entry that has a card, which it shows as well.</summary>
    private static string LinkWithCard(string address, string text) => $"<a href=\"{address}\" data-card=\"true\">{text}</a>";
    private static string Red(string text) => $"<span class=\"reference-not-found\">{text}</span>";

    [Theory]
    [InlineData("$title", "John Doe")]
    [InlineData("$name", "john")]
    [InlineData("$fileName", "john.md")]
    [InlineData("$path", "/people/john.md")]
    [InlineData("$directory", "/people")]
    public async Task Something_about_the_entry_is_shown_by_a_reference_to_it(string variable, string shown)
    {
        string card = Card("/people/john.md", shown);
        Assert.Equal($"Ask {card}, {card} or {LinkWithCard("/people/john.md", shown)}. ({shown})",
            await ShownAsync($"Ask @john{variable}, /people/john.md{variable} or <../people/john.md{variable}:link>. (<@john{variable}:inplace>)"));
        // It wins over the title of the keyword, but not over a text of its own
        Assert.Equal($"{LinkWithCard("/people/john.md", shown)} {LinkWithCard("/people/john.md", "he")} {LinkWithCard("/people/john.md", "Johnny")} {shown} {shown}",
            await ShownAsync($"@titled{variable} [he](@titled{variable}) @titled @text{variable} [he](@john{variable}:inplace)"));
    }

    [Fact]
    public async Task The_times_and_the_size_are_those_of_the_file()
    {
        FileInfo file = new(Tree.Physical("people/john.md"));
        file.LastWriteTime = new DateTime(2026, 3, 4, 12, 0, 0);
        string size = file.Length + " B";

        Assert.Equal($"2026-03-04 {size}", await ShownAsync("@john$modified:inplace @john$size:inplace"));
        // Where the disk doesn't know when it was made, there is nothing to show
        Assert.Matches(OperatingSystem.IsWindows() ? @"^\d{4}-\d\d-\d\d$" : "@john", await ShownAsync("@john$created:inplace"));
    }

    [Fact]
    public async Task A_directory_and_a_file_that_is_no_markdown_have_them_too()
    {
        Tree.File("docs/data.tar.gz", "x");
        Assert.Equal($"{Card("/people", "people")} {Card("/people", "/")} {Link("/docs/data.tar.gz", "data.tar")} {Link("/docs/data.tar.gz", "data.tar.gz")}",
            await ShownAsync("/people$title /people$directory ./data.tar.gz$name ./data.tar.gz$title"));
        // Nothing to show: as it is written, and red where it is to be put in place
        Assert.Equal($"{Card("/people", "/people$size")} {Red("/people$size:inplace")}", await ShownAsync("/people$size /people$size:inplace"));
    }

    [Fact]
    public async Task Any_other_dollar_is_a_character_like_any_other()
    {
        Tree.File("docs/US$prices.md", "x");
        Tree.File("docs/odd$title", "x");
        Tree.Keywords("docs", Cfg.Keywords("", ("a.md", """{ "name": "@a" }""")));

        Assert.Equal($"{Card("/docs/US$prices.md", "./US$prices.md")} {Card("/docs/US$prices.md", "US$prices")} {Link("/docs/odd$title", "./odd%24title")} "
            + $"@cash$size {Red("./a.md$nothing")} @a$nothing", (await ShownAsync(
            "./US$prices.md ./US$prices.md$name ./odd%24title @cash$size ./a.md$nothing @a$nothing")).Replace("%24", "$").Replace("./odd$title<", "./odd%24title<"));
        // Nor do two of them make math
        Assert.DoesNotContain("class=\"math\"", await ShownAsync("./a.md$name and ./a.md$name, @other$title and @other$title"));
    }

    [Fact]
    public async Task A_field_shows_its_value()
    {
        Assert.Equal($"Call {Card("/people/john.md#phone", "+43 660 123")}, {LinkWithCard("/people/john.md#phone", "+43 660 123")}: +43 <strong>660</strong> 123",
            await ShownAsync("Call @john#phone, @titled#phone: @john#phone:inplace"));
        Assert.Equal(Card("/people/john.md#pets", "Rex, Tom"), await ShownAsync("/people/john.md#pets"));
        // Several lines, nothing, a heading and what isn't there stay as they are written
        Assert.Equal(string.Join(' ', new[] { "about", "empty", "home", "fax" }.Select(name => Card($"/people/john.md#{name}", "@john#" + name))),
            await ShownAsync("@john#about @john#empty @john#home @john#fax"));

        Tree.File("people/john.md", "phone:: " + new string('1', 256));
        Assert.Equal(Card("/people/john.md#phone", "@john#phone"), await ShownAsync("@john#phone"));
    }

    [Fact]
    public async Task A_value_can_not_bring_markup_along()
    {
        Tree.File("people/john.md", "# \"*x*\" & [y](javascript:1)\n\nphone:: <img src=x> ./a.md \"q\"\n");
        Assert.Equal($"{Card("/people/john.md", "&quot;x&quot; &amp; y")} &quot;x&quot; &amp; y", await ShownAsync("@john$title <@john$title:inplace>"));
        Assert.Equal(Card("/people/john.md#phone", "&lt;img src=x&gt; ./a.md &quot;q&quot;"), await ShownAsync("@john#phone"));
    }

    [Fact]
    public async Task In_a_list_a_value_is_shown_as_its_type_says()
    {
        Tree.File("people/.listdef.json", ListDefinitions.Of(""" "code": "string", "friend": "reference" """));
        Tree.File("people/john.md", "code:: *a*\nfriend:: ./jane.md$name\n");
        Tree.File("people/jane.md", "# Jane\n");

        Assert.Equal(Card("/people/john.md#code", "*a*"), await ShownAsync("@john#code"));
        // The value of a field of the type reference shows it, rather than the title
        Assert.Contains(">jane</a>", await BodyOf(await Client.GetAsync(Users.Alice, "/people/john.md")));
        Tree.File("people/john.md", "friend:: ./jane.md\n");
        Assert.Contains(">Jane</a>", await BodyOf(await Client.GetAsync(Users.Alice, "/people/john.md")));
    }

    [Fact]
    public async Task The_references_in_a_value_or_title_show_there_what_they_show_in_their_file()
    {
        Tree.File("people/office.md", "# Office\n\nphone:: +43 1 555\n");
        Tree.File("people/city.md", "Vienna\n");
        Tree.File("people/long.md", "one\n\ntwo\n");
        Tree.File("people/john.md", "# John of @city\n\nphone:: @office#phone (*work*)\nhome:: @city\nwhere:: /people/office.md$title, @john$name $name\n"
            + "text:: \\@city `@city` ./missing.md:inplace @long:inplace\nboth:: a\nboth:: @city\nunder:: @office#phone:inplace\n");
        Tree.Keywords("people", Cfg.Keywords("", ("john.md", """{ "name": "@john" }"""), ("office.md", """{ "name": "@office" }"""),
            ("city.md", """{ "name": "@city", "type": "inplace" }"""), ("long.md", """{ "name": "@long" }""")));

        Assert.Equal($"{Card("/people/john.md", "John of Vienna")} John of Vienna", await ShownAsync("@john$title <@john$title:inplace>"));
        foreach ((string field, string shown) in new[]
            {
                ("phone", "+43 1 555 (work)"), ("home", "Vienna"), ("where", "Office, @john$name john"), ("both", "a, Vienna"), ("under", "+43 1 555"),
                // (What would be more than a line is a link there)
                ("text", "@city @city ./missing.md:inplace @long")
            })
            Assert.Equal(Card($"/people/john.md#{field}", shown), await ShownAsync("@john#" + field));
    }

    [Fact]
    public async Task Values_that_show_each_other_come_to_an_end()
    {
        Tree.File("docs/one.md", "# One ./two.md$title\n\na:: 1 ./two.md#b\n");
        Tree.File("docs/two.md", "# Two ./one.md$title\n\nb:: 2 ./one.md#a\n");

        Assert.Equal(Card("/docs/one.md#a", "1 2 1 ./two.md#b"), await ShownAsync("./one.md#a"));
        Assert.Equal(Card("/docs/one.md", "One Two One ./two.md$title"), await ShownAsync("./one.md$title"));
    }

    [Fact]
    public async Task What_a_value_mentions_is_looked_up_for_who_reads_it()
    {
        Tree.File("vault/secret.md", "phone:: 555\n");
        Tree.File("people/john.md", "phone:: /vault/secret.md#phone\n");

        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(Card("/people/john.md#phone", "/vault/secret.md#phone"), await ShownAsync("@john#phone"));
            Assert.Equal(Card("/people/john.md#phone", "555"), await ShownAsync("@john#phone", Users.Admin));
        }
    }

    [Fact]
    public async Task Nothing_is_told_of_an_entry_that_the_reader_may_not_open()
    {
        Tree.File("vault/secret.md", "# Secret title\n\nphone:: 555\n");
        Tree.Keywords("vault", Cfg.Keywords("", ("secret.md", """{ "name": "@secret" }""")));
        const string Text = "@secret$title /vault/secret.md$title /vault/secret.md#phone";

        for (int i = 0; i < 2; i++)
        {
            Assert.Equal($"@secret$title {Red("/vault/secret.md$title")} {Red("/vault/secret.md#phone")}", await ShownAsync(Text));
            Assert.Equal($"{Card("/vault/secret.md", "Secret title")} {Card("/vault/secret.md", "Secret title")} {Card("/vault/secret.md#phone", "555")}",
                await ShownAsync(Text, Users.Admin));
        }
    }

    [Fact]
    public async Task Of_one_that_a_password_locks_there_is_only_the_link()
    {
        Tree.File("safe/inside.md", "# Inside\n\nphone:: 555\n");
        Tree.Keywords("safe", Cfg.Keywords("", ("inside.md", """{ "name": "@safe" }""")));
        Assert.Equal($"{Link("/safe/inside.md", "@safe$title")} {Link("/safe/inside.md", "/safe/inside.md$size:inplace"[..^8])} {Link("/safe/inside.md#phone", "@safe#phone")}",
            await ShownAsync("@safe$title /safe/inside.md$size:inplace @safe#phone"));

        string unlocked = await BodyOf(await GetWithPasswordAsync(Users.Alice, "/docs/page.md", SafePassword));
        Assert.Contains(">Inside</a>", unlocked);
        Assert.Contains(">555</a>", unlocked);
    }

    [Fact]
    public async Task The_editor_colors_them_as_references()
    {
        const string Text = "@john$title ./a.md$size /people$size:inplace ./a.md$no @john$no";
        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/a.md?references", Text);
        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal(["@john$title True", "./a.md$size True", "/people$size:inplace False", "./a.md$no False"],
            (await response.Content.ReadFromJsonAsync<ColoredReference[]>(TestContext.Current.CancellationToken))!.Select(found => $"{Text[found.Start..found.End]} {found.IsFound}"));
    }

    [Fact]
    public async Task Elsewhere_they_are_links_with_the_same_text()
    {
        _ = Tree.File("docs/page.md", "@john$title, @john#phone, <@john$name:inplace>! [x](@john$name:inplace)");
        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md?commonMark"));
        using JsonDocument options = JsonDocument.Parse(Regex.Match(body, "id=\"file-editor-options\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value);
        Assert.Equal("[John Doe](/people/john.md), [+43 660 123](/people/john.md#phone), john! john",
            Regex.Replace(options.RootElement.GetProperty("contents").GetString()!, @"https?://[^/]+", ""));
    }
}
