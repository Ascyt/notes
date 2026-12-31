using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notes.Tests.Integration.Keywords;

/// <summary>
/// The dialog of the keywords of an entry (<c>?fragment=keywords</c>) and saving them (<c>POST ?keyword-parts</c>): docs/administration/keywords.md,
/// The keywords button; security specification, Keywords.
/// </summary>
public sealed class KeywordsDialogTests(NotesAppFactory app) : IntegrationTest(app)
{
    private const string Button = "id=\"keywords-button\"";

    /// <summary>Alice may change the keywords in docs, bob may see them, and nobody else.</summary>
    private void Permit() => Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(keywordsAllow: ["u:alice"], keywordsReadonly: ["u:bob"], configAllow: ["u:carol"])));

    private Task<HttpResponseMessage> DialogAsync(TestUser user, string address) => Client.GetAsync(user, address + "?fragment=keywords");

    private async Task<JsonElement> OptionsAsync(TestUser user, string address)
    {
        HttpResponseMessage response = await DialogAsync(user, address);
        await AssertStatus(HttpStatusCode.OK, response);
        string options = Regex.Match(await BodyOf(response), "data-options[^>]*>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        return JsonDocument.Parse(options).RootElement;
    }

    private static string TextOf(JsonElement options, string part)
        => options.GetProperty("parts").EnumerateArray().Single(shown => shown.GetProperty("key").GetString() == part).GetProperty("text").GetString()!;

    private Task<HttpResponseMessage> SaveAsync(TestUser user, string address, params (string Part, string Text)[] parts)
        => Client.PostJsonAsync(user, address + "?keyword-parts", parts.ToDictionary(part => part.Part, part => part.Text));

    private async Task<JsonElement> ProblemsAsync(TestUser user, string address, params (string Part, string Text)[] parts)
    {
        HttpResponseMessage response = await SaveAsync(user, address, parts);
        await AssertStatus(HttpStatusCode.BadRequest, response);
        return JsonDocument.Parse(await BodyOf(response)).RootElement.GetProperty("problems");
    }

    [Theory]
    [InlineData("/docs")]
    [InlineData("/docs/a.md")]
    public async Task Who_has_it_is_up_to_the_permissions(string address)
    {
        Permit();
        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
        {
            Assert.Contains(Button, await BodyOf(await Client.GetAsync(user, address)));
            Assert.Contains("data-save", await BodyOf(await DialogAsync(user, address)));
        }

        Assert.Contains(Button, await BodyOf(await Client.GetAsync(Users.Bob, address)));
        Assert.DoesNotContain("data-save", await BodyOf(await DialogAsync(Users.Bob, address)));
        await AssertStatus(HttpStatusCode.Forbidden, await SaveAsync(Users.Bob, address, ("keywords", "[]")));

        // (Carol may change the configuration, which gives nothing of the keywords)
        foreach (TestUser user in new[] { Users.Carol, Users.Anonymous })
        {
            Assert.DoesNotContain(Button, await BodyOf(await Client.GetAsync(user, address)));
            await AssertStatus(HttpStatusCode.NotFound, await DialogAsync(user, address));
            await AssertStatus(HttpStatusCode.NotFound, await SaveAsync(user, address, ("keywords", "[]")));
        }
        Assert.Null(Tree.ReadKeywords("docs"));
    }

    /// <summary>The rows of the list of usable keywords, those further down first: what is in each cell, without tags.</summary>
    private async Task<string[]> UsableAsync(TestUser user, string address)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address + "?fragment=usable-keywords");
        await AssertStatus(HttpStatusCode.OK, response);
        return [.. Regex.Matches(await BodyOf(response), "<li class=\"usable-keyword\">\\s*<span>(.*?)</li>", RegexOptions.Singleline)
            .Select(row => WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(row.Groups[1].Value, "</span>\\s*<span>|<span class[^>]*>", " | "), "<[^>]*>", "")).Trim())];
    }

    [Fact]
    public async Task The_usable_keywords_are_listed_with_what_they_show_and_whether_they_need_brackets()
    {
        Permit();
        Tree.File("people/john.md", "# John Doe\n");
        Tree.File("people/city.md", "Vienna\n");
        Tree.File("people/plan.pdf", "x");
        Tree.File("vault/secret.md", "# Secret name\n");
        Tree.Keywords("people", Cfg.Keywords("\"default\": { \"namePrefix\": \"@\" }, \"keywords\": [{ \"name\": \"@people\" }]",
            ("john.md", """{ "name": "john" }, { "name": "jd", "type": "link", "title": "Johnny" }, { "name": "yes!" }, { "name": "twice" }"""),
            ("city.md", """{ "name": "city", "type": "inplace", "requireExplicitTag": true }, { "name": "twice" }"""), ("plan.pdf", """{ "name": "plan" }""")));
        Tree.Keywords("vault", Cfg.Keywords("", ("secret.md", """{ "name": "@secret" }""")));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \".\" }, { \"path\": \"/people\" }, { \"path\": \"/vault\" }]",
            ("a.md", """{ "name": "own" }""")));

        string[] ofOthers =
        [
            "<@city> | Only counts in angle brackets | In place | city.md", "@jd | Link, \"Johnny\" | John Doe", "@john | Card | John Doe",
            "@plan | Link | plan.pdf"
        ];
        string[] ofDirectory = await UsableAsync(Users.Alice, "/docs");
        // (The directory is listed after what is in it, as it is in the one above)
        Assert.Equal([.. ofOthers, "<@yes!> | Only counts in angle brackets | Card | John Doe", "@people | Card | people"], ofDirectory.Where(row => !row.StartsWith("own ")));
        Assert.Contains(ofDirectory, row => row.StartsWith("own | Card | "));
        // A file can't use its own, and what the reader can't open isn't there
        Assert.Equal(ofDirectory.Where(row => !row.StartsWith("own ")), await UsableAsync(Users.Bob, "/docs/a.md"));
        Assert.Contains("@secret | Card | Secret name", await UsableAsync(Users.Admin, "/docs"));

        // Each is in the fold of the directory its entry is in, and only what has a card says so
        string html = await BodyOf(await Client.GetAsync(Users.Alice, "/docs?fragment=usable-keywords"));
        Assert.Equal(["docs 1", "people 5"], Regex.Matches(html, "<summary>(.*?)</summary>").Select(fold => Regex.Replace(fold.Groups[1].Value, "<[^>]*>", "").Trim()));
        Assert.Contains("<a href=\"/people/city.md\" data-card=\"true\">", html);
        Assert.Contains("<a href=\"/people/plan.pdf\" data-card=\"false\">", html);
        Assert.DoesNotContain("vault", html);

        // The root is a directory like any other
        Tree.Keywords("", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/vault\" }]"));
        Assert.Equal(["@secret | Card | Secret name"], await UsableAsync(Users.Admin, "/"));
    }

    [Fact]
    public async Task The_usable_keywords_are_for_who_gets_the_dialog_and_of_what_can_use_some()
    {
        Permit();
        Tree.File("docs/plain.txt", "x");
        foreach (TestUser user in new[] { Users.Carol, Users.Anonymous })
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(user, "/docs?fragment=usable-keywords"));

        Assert.Empty(await UsableAsync(Users.Alice, "/docs"));
        Assert.Contains("data-usable", await BodyOf(await DialogAsync(Users.Alice, "/docs/a.md")));
        Assert.DoesNotContain("data-usable", await BodyOf(await DialogAsync(Users.Alice, "/docs/plain.txt")));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/plain.txt?fragment=usable-keywords"));
    }

    [Fact]
    public async Task The_parts_of_a_directory_are_saved_and_shown_without_anything_of_its_files()
    {
        Permit();
        Tree.Keywords("docs", Cfg.Keywords("\"default\": { \"namePrefix\": \"@\" }", ("secret-name.md", "{ \"name\": \"hidden\" }")));
        const string Own = "[\r\n    { \"name\": \"docs\" } // ours\r\n]";

        HttpResponseMessage saved = await SaveAsync(Users.Alice, "/docs", ("keywords", Own), ("includeFrom", "[{ \"path\": \".\" }]"));

        await AssertStatus(HttpStatusCode.OK, saved);
        Assert.True(JsonDocument.Parse(await BodyOf(saved)).RootElement.GetProperty("hasSome").GetBoolean());
        JsonElement options = await OptionsAsync(Users.Bob, "/docs");
        Assert.Equal(["keywords", "default", "includeFrom"], options.GetProperty("parts").EnumerateArray().Select(part => part.GetProperty("key").GetString()));
        Assert.Equal(Own.Replace("\r\n", "\n"), TextOf(options, "keywords"));
        Assert.Equal("{ \"namePrefix\": \"@\" }", TextOf(options, "default"));
        Assert.Equal("[{ \"path\": \".\" }]", TextOf(options, "includeFrom"));
        // (Its own default is for what is in it)
        Assert.Equal("", options.GetProperty("namePrefix").GetString());
        string dialog = await BodyOf(await DialogAsync(Users.Bob, "/docs"));
        Assert.DoesNotContain("secret-name", dialog);
        Assert.DoesNotContain("hidden\\", dialog);
        Assert.Contains("secret-name.md", Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task A_file_has_its_keywords_and_what_applies_to_them()
    {
        Permit();
        Tree.Keywords("", Cfg.Keywords("\"default\": { \"recursive\": true, \"namePrefix\": \"x.\", \"type\": \"inplace\" }"));
        Tree.Keywords("docs", Cfg.Keywords("\"default\": { \"namePrefix\": \"y.\", \"requireExplicitTag\": true }"));

        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/docs/a.md", ("keywords", "[{ \"name\": \"first\" }]")));

        JsonElement options = await OptionsAsync(Users.Alice, "/docs/a.md");
        Assert.Equal(["keywords", "default"], options.GetProperty("parts").EnumerateArray().Select(part => part.GetProperty("key").GetString()));
        Assert.Equal("[{ \"name\": \"first\" }]", TextOf(options, "keywords"));
        Assert.Equal("{\n    \"namePrefix\": \"x.y.\",\n    \"type\": \"inplace\",\n    \"requireExplicitTag\": true\n}", TextOf(options, "default"));
        Assert.Equal("x.y.", options.GetProperty("namePrefix").GetString());
        Assert.True(options.GetProperty("needsBrackets").GetBoolean());
        // The directory decides the others
        foreach (string part in new[] { "default", "includeFrom", "files", "version" })
            await AssertStatus(HttpStatusCode.BadRequest, await SaveAsync(Users.Alice, "/docs/a.md", (part, "null")));

        // None any more: the button isn't green any more, and the entry of the file gone
        Assert.Matches("keywords-button[^>]*text-success", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md")));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/docs/a.md", ("keywords", " ")));
        Assert.DoesNotContain("a.md", Tree.ReadKeywords("docs"));
        Assert.Matches("keywords-button[^>]*text-body", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md")));
    }

    [Fact]
    public async Task What_is_wrong_is_said_at_its_part_and_nothing_is_saved()
    {
        Permit();

        JsonElement problems = await ProblemsAsync(Users.Alice, "/docs", ("keywords", "[{ \"name\": \"right\" }]"), ("default", "{ \"type\": \"big\" }"),
            ("includeFrom", "[{ \"path\": \"/nowhere\" }]"));

        Assert.Equal(["default", "includeFrom"], problems.EnumerateObject().Select(problem => problem.Name));
        Assert.Contains("default.type", problems.GetProperty("default").GetString());
        Assert.Null(Tree.ReadKeywords("docs"));
        foreach (string body in new[] { "", "[]", "{ \"keywords\": null }", "{ \"keywords\": [] }", "{ \"files\": \"[]\" }" })
            await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, "/docs?keyword-parts", body));
        Assert.Null(Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task A_directory_that_can_not_be_opened_is_refused_like_one_that_is_not_there_unless_it_was_listed()
    {
        Permit();
        _ = Tree.Dir("closed");
        Tree.Perms("closed", Cfg.PermsText(Cfg.Perms(inherit: false)));

        string closed = (await ProblemsAsync(Users.Alice, "/docs", ("includeFrom", "[{ \"path\": \"/closed\" }]"))).GetProperty("includeFrom").GetString()!;
        string missing = (await ProblemsAsync(Users.Alice, "/docs", ("includeFrom", "[{ \"path\": \"/missing\" }]"))).GetProperty("includeFrom").GetString()!;
        Assert.Equal(missing, closed.Replace("closed", "missing"));

        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Admin, "/docs", ("includeFrom", "[{ \"path\": \"/closed\" }]")));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/docs", ("includeFrom", "[{ \"path\": \"/closed\" }, { \"path\": \".\" }]")));
        Assert.Contains("\"/closed\" }, {", Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task A_file_that_is_not_valid_can_be_put_right_and_names_files_only_to_admins()
    {
        Permit();
        Tree.Keywords("docs", Cfg.Keywords("\"keywords\": [{ \"name\": \"a b\" }]", ("a.md", "{ \"name\": \"c d\" }")));

        string shown = await BodyOf(await DialogAsync(Users.Alice, "/docs"));
        Assert.Contains("data-warning", shown);
        Assert.Contains("keywords[0].name", shown);
        Assert.DoesNotContain("files[0]", shown);
        Assert.Contains("files[0]", await BodyOf(await DialogAsync(Users.Admin, "/docs")));

        // The directory's is right then, but that of the file isn't yet
        HttpResponseMessage saved = await SaveAsync(Users.Alice, "/docs", ("keywords", "[{ \"name\": \"ab\" }]"));
        await AssertStatus(HttpStatusCode.OK, saved);
        Assert.NotNull(JsonDocument.Parse(await BodyOf(saved)).RootElement.GetProperty("warning").GetString());
        saved = await SaveAsync(Users.Alice, "/docs/a.md", ("keywords", "[{ \"name\": \"cd\" }]"));
        await AssertStatus(HttpStatusCode.OK, saved);
        Assert.Null(JsonDocument.Parse(await BodyOf(saved)).RootElement.GetProperty("warning").GetString());
        Assert.DoesNotContain("data-warning", await BodyOf(await DialogAsync(Users.Alice, "/docs")));
    }

    [Theory]
    [InlineData("{ \"version\": \"1.0.0\", \"keywords\": [")]
    [InlineData("{ \"version\": \"99.0.0\", \"keywords\": [] }")]
    public async Task One_that_can_not_be_read_is_left_as_it_is(string text)
    {
        Permit();
        Tree.Keywords("docs", text);

        string shown = await BodyOf(await DialogAsync(Users.Alice, "/docs"));

        Assert.Contains("data-warning", shown);
        Assert.DoesNotContain("data-save", shown);
        await AssertStatus(HttpStatusCode.Conflict, await SaveAsync(Users.Alice, "/docs", ("keywords", "[{ \"name\": \"a\" }]")));
        Assert.Equal(text, Tree.ReadKeywords("docs"));
    }

    [Fact]
    public async Task What_is_saved_counts_at_once()
    {
        Permit();
        _ = Tree.File("docs/page.md", "Ask @first");

        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/docs/a.md", ("keywords", "[{ \"name\": \"@first\" }]")));

        Assert.Contains("href=\"/docs/a.md\" class=\"reference\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md")));
    }
}
