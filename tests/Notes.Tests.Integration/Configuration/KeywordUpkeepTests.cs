using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Configuration;

/// <summary>What the app does for keywords by itself (docs/administration/keywords.md): empty lists, and entries that are moved or copied.</summary>
public sealed class KeywordUpkeepTests(NotesAppFactory app) : PasswordTest(app)
{
    private const string Recursive = "\"keywordDefault\": { \"recursive\": true }";

    private static string Folder(string settings, params string[] files)
        => $$"""{ "version": "{{Cfg.Version}}", "gitignore": false, {{(settings == "" ? "" : settings + ", ")}}"files": [{{string.Join(", ", files)}}] }""";

    private static string FileEntry(string name, string more = "") => $"{{ \"name\": \"{name}\"{more} }}";
    private const string Empty = ", \"keywords\": []";
    private static string Keyword(string name) => $", \"keywords\": [{{ \"name\": \"{name}\" }}]";

    /// <summary>The entries of the files in the configuration, without the space between them.</summary>
    private string FilesOf(string directory)
        => JsonNode.Parse(Tree.ReadConfig(directory)!, documentOptions: new() { CommentHandling = JsonCommentHandling.Skip })!["files"]!.ToJsonString().Replace("\"", "'");

    private string? EntryOfKeyword(string name)
    {
        KeywordIndex index = App.Services.GetRequiredService<KeywordIndex>();
        return string.Join(' ', index.UsableIn("all").MeaningsOf(name, true).SelectMany(meaning => meaning.Keywords).Select(keyword => keyword.VirtualPath));
    }

    private void TakeAllKeywords() => Tree.Config("all", Folder("\"useKeywordsFrom\": [{ \"path\": \"/\", \"recursive\": true }]"));

    [Fact]
    public async Task Saving_a_default_puts_the_empty_lists_where_it_reaches_and_takes_them_out_again()
    {
        Tree.File("people/a.md", "a");
        Tree.File("people/b.md", "b");
        Tree.File("people/deep/er/c.md", "c");
        Tree.File("people/deep/d.md", "d");
        Tree.Config("people/deep/er", Folder("", FileEntry("c.md")));

        HttpResponseMessage saved = await Client.PostAsync(Users.Admin, "/people?config", Folder("\"keywordDefault\": {}", FileEntry("a.md", Keyword("a"))));
        await AssertStatus(HttpStatusCode.OK, saved);
        Assert.Contains("{ \"name\": \"b.md\", \"keywords\": [] }", await BodyOf(saved));
        Assert.Equal("[{'name':'a.md','keywords':[{'name':'a'}]},{'name':'b.md','keywords':[]}]", FilesOf("people"));
        Assert.Equal("[{'name':'c.md'}]", FilesOf("people/deep/er"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/people?config", Folder(Recursive, FileEntry("a.md", Keyword("a")))));
        Assert.Equal("[{'name':'c.md','keywords':[]}]", FilesOf("people/deep/er"));
        Assert.Null(Tree.ReadConfig("people/deep")); // none is made for it

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/people?config", Folder("", FileEntry("a.md", Keyword("a")), FileEntry("b.md", Empty))));
        Assert.Equal("[{'name':'a.md','keywords':[{'name':'a'}]},{'name':'b.md'}]", FilesOf("people"));
        Assert.Equal("[{'name':'c.md'}]", FilesOf("people/deep/er"));
    }

    [Fact]
    public async Task A_file_that_is_added_gets_one_where_a_default_reaches_it()
    {
        Tree.Config("docs", Folder(Recursive));
        Tree.Config("team", Folder(""));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "docs", "readme.md"));
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "team", "readme.md"));

        Assert.Equal("[{'name':'readme.md','keywords':[]}]", FilesOf("docs"));
        Assert.Equal("[{'name':'readme.md'}]", FilesOf("team"));
    }

    [Fact]
    public async Task The_page_of_a_file_with_an_empty_list_still_says_what_could_be_set()
    {
        Tree.Config("docs", Folder(Recursive, FileEntry("a.md", Empty)));

        string page = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Admin, "/docs/a.md?config")));

        Assert.Contains("keywords", page);
        Assert.Contains("A password protects this file", page);
    }

    [Fact]
    public async Task A_moved_file_keeps_its_keywords_also_where_there_was_no_configuration()
    {
        TakeAllKeywords();
        Tree.Config("docs", Folder("", FileEntry("a.md", ", \"keywords\": [{ \"name\": \"first\", \"title\": \"The first\" /* mine */ }]")));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "team", "docs/a.md"));

        Assert.Equal("team/a.md", EntryOfKeyword("first"));
        Assert.Contains("/* mine */", Tree.ReadConfig("team"));
        Assert.Equal("[]", FilesOf("docs"));
    }

    [Fact]
    public async Task A_moved_directory_keeps_all_of_them_and_is_reached_by_what_is_above_it_now()
    {
        TakeAllKeywords();
        Tree.File("docs/part/in/x.md", "x");
        Tree.Config("docs/part", Folder("\"keywords\": [{ \"name\": \"part\" }]"));
        Tree.Config("docs/part/in", Folder("", FileEntry("x.md", Keyword("x")), FileEntry("y.md")));
        Tree.File("docs/part/in/y.md", "y");
        Tree.Config("team", Folder("\"keywordDefault\": { \"recursive\": true, \"namePrefix\": \"@\" }"));

        // (Whoever may not see the configurations moves the entries without them)
        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
        {
            await AssertStatus(HttpStatusCode.OK, await TransferAsync(user, "move", "team", "docs/part"));
            Assert.Equal("team/part", EntryOfKeyword("@part"));
            Assert.Equal("team/part/in/x.md", EntryOfKeyword("@x"));
            Assert.Contains("{'name':'y.md','keywords':[]}", FilesOf("team/part/in"));

            await AssertStatus(HttpStatusCode.OK, await TransferAsync(user, "move", "docs", "team/part"));
            Assert.Equal("docs/part", EntryOfKeyword("part"));
            Assert.Equal("docs/part/in/x.md", EntryOfKeyword("x"));
            Assert.Contains("{'name':'y.md'}", FilesOf("docs/part/in"));
        }
    }

    [Fact]
    public async Task A_copy_has_none()
    {
        TakeAllKeywords();
        Tree.File("docs/part/x.md", "x");
        Tree.Config("docs/part", Folder("\"keywords\": [{ \"name\": \"part\" }]", FileEntry("x.md", Keyword("x"))));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "copy", "team", "docs/part"));
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "copy", "team", "docs/part/x.md"));

        Assert.True(Tree.Exists("team/part/x.md"));
        Assert.Equal("[{'name':'x.md'}]", FilesOf("team/part"));
        Assert.Equal("docs/part", EntryOfKeyword("part"));
        Assert.Equal("docs/part/x.md", EntryOfKeyword("x"));
    }

    [Fact]
    public async Task What_is_moved_with_a_password_keeps_both()
    {
        TakeAllKeywords();
        JsonObject papers = JsonNode.Parse(Tree.ReadConfig("papers")!)!.AsObject();
        papers["files"]!.AsArray().First(file => (string?)file!["name"] == "pw.md")!["keywords"] = new JsonArray(new JsonObject { ["name"] = "sealed" });
        Tree.Config("papers", papers.ToJsonString());

        HttpResponseMessage selected = await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/?selection=add", FilePassword,
            new StringContent("{\"paths\":[\"papers/pw.md\"]}", System.Text.Encoding.UTF8, "application/json"));
        long version = JsonDocument.Parse(await BodyOf(selected)).RootElement.GetProperty("version").GetInt64();
        await AssertStatus(HttpStatusCode.OK, await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/docs?transfer=move", FilePassword,
            new StringContent($"{{\"version\":{version}}}", System.Text.Encoding.UTF8, "application/json")));

        Assert.Equal("docs/pw.md", EntryOfKeyword("sealed"));
        Assert.NotNull(App.Services.GetRequiredService<FolderConfigStore>().Get(Tree.Physical("docs")).Config!.FindFile("pw.md")!.PasswordHash);
    }
}
