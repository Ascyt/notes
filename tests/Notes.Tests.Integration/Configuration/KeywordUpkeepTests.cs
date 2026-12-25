using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Configuration;

/// <summary>What becomes of the keywords of entries that are moved, copied or deleted (docs/administration/keywords.md).</summary>
public sealed class KeywordUpkeepTests(NotesAppFactory app) : PasswordTest(app)
{
    private static string Keyword(string name) => $"{{ \"name\": \"{name}\" }}";
    private static string Own(string name) => $"\"keywords\": [{Keyword(name)}]";

    private string? EntryOfKeyword(string name)
    {
        KeywordIndex index = App.Services.GetRequiredService<KeywordIndex>();
        return string.Join(' ', index.UsableIn("all").MeaningsOf(name, true).SelectMany(meaning => meaning.Keywords).Select(keyword => keyword.VirtualPath));
    }

    private void TakeAllKeywords() => Tree.Keywords("all", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/\", \"recursive\": true }]"));

    [Fact]
    public async Task A_moved_file_keeps_its_keywords_also_where_there_were_none()
    {
        TakeAllKeywords();
        Tree.Keywords("docs", Cfg.Keywords("", ("a.md", "{ \"name\": \"first\", \"title\": \"The first\" /* mine */ }")));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "team", "docs/a.md"));

        Assert.Equal("team/a.md", EntryOfKeyword("first"));
        Assert.Contains("/* mine */", Tree.ReadKeywords("team"));
        Assert.Equal([], ConfigText.FileNames(Tree.ReadKeywords("docs")!));
    }

    [Fact]
    public async Task A_moved_directory_keeps_all_of_them_and_is_reached_by_what_is_above_it_now()
    {
        TakeAllKeywords();
        Tree.File("docs/part/in/x.md", "x");
        Tree.Keywords("docs/part", Cfg.Keywords(Own("part")));
        Tree.Keywords("docs/part/in", Cfg.Keywords("", ("x.md", Keyword("x"))));
        Tree.Keywords("team", Cfg.Keywords("\"default\": { \"recursive\": true, \"namePrefix\": \"@\" }"));

        // (Whoever may not see the files with the settings moves the entries without them)
        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
        {
            await AssertStatus(HttpStatusCode.OK, await TransferAsync(user, "move", "team", "docs/part"));
            Assert.Equal("team/part", EntryOfKeyword("@part"));
            Assert.Equal("team/part/in/x.md", EntryOfKeyword("@x"));

            await AssertStatus(HttpStatusCode.OK, await TransferAsync(user, "move", "docs", "team/part"));
            Assert.Equal("docs/part", EntryOfKeyword("part"));
            Assert.Equal("docs/part/in/x.md", EntryOfKeyword("x"));
        }
    }

    [Fact]
    public async Task What_is_set_for_the_entries_in_a_directory_goes_along_for_admins_only()
    {
        TakeAllKeywords();
        Tree.File("docs/part/x.md", "x");
        Tree.Keywords("docs/part", Cfg.Keywords("\"default\": { \"namePrefix\": \"@\" }", ("x.md", Keyword("x"))));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "move", "team", "docs/part"));
        Assert.Equal("team/part/x.md", EntryOfKeyword("@x"));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "docs", "team/part"));
        Assert.Equal("docs/part/x.md", EntryOfKeyword("x"));
    }

    [Fact]
    public async Task A_copy_has_none()
    {
        TakeAllKeywords();
        Tree.File("docs/part/x.md", "x");
        Tree.Keywords("docs/part", Cfg.Keywords("\"default\": { \"namePrefix\": \"@\" }, " + Own("part"), ("x.md", Keyword("x"))));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "copy", "team", "docs/part"));
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "copy", "team", "docs/part/x.md"));

        Assert.True(Tree.Exists("team/part/x.md"));
        DirectoryKeywords copied = App.Services.GetRequiredService<FolderConfigStore>().Get(Tree.Physical("team/part")).Keywords;
        Assert.Equal("@", copied.Default?.NamePrefix);
        Assert.Empty(copied.Own);
        Assert.Empty(copied.OfFiles);
        Assert.Null(Tree.ReadKeywords("team"));
        Assert.Equal("docs/part", EntryOfKeyword("part"));
        Assert.Equal("docs/part/x.md", EntryOfKeyword("@x"));
    }

    [Fact]
    public async Task A_deleted_file_leaves_none()
    {
        TakeAllKeywords();
        Tree.Keywords("docs", Cfg.Keywords("", ("a.md", Keyword("first"))));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "delete", "docs", "docs/a.md"));

        Assert.Equal("", EntryOfKeyword("first"));
        Assert.Equal([], ConfigText.FileNames(Tree.ReadKeywords("docs")!));
    }

    [Fact]
    public async Task What_is_moved_with_a_password_keeps_both()
    {
        TakeAllKeywords();
        Tree.Keywords("papers", Cfg.Keywords("", ("pw.md", Keyword("sealed"))));

        HttpResponseMessage selected = await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/?selection=add", FilePassword,
            new StringContent("{\"paths\":[\"papers/pw.md\"]}", System.Text.Encoding.UTF8, "application/json"));
        long version = JsonDocument.Parse(await BodyOf(selected)).RootElement.GetProperty("version").GetInt64();
        await AssertStatus(HttpStatusCode.OK, await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/docs?transfer=move", FilePassword,
            new StringContent($"{{\"version\":{version}}}", System.Text.Encoding.UTF8, "application/json")));

        Assert.Equal("docs/pw.md", EntryOfKeyword("sealed"));
        Assert.NotNull(App.Services.GetRequiredService<FolderConfigStore>().Get(Tree.Physical("docs")).Config!.FindFile("pw.md")!.PasswordHash);
    }
}
