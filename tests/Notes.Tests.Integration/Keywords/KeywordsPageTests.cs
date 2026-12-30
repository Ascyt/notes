using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notes.Tests.Integration.Keywords;

/// <summary>
/// The keywords of an entry as text (<c>?keywords</c>): docs/administration/keywords.md, The file as text; security specification, Keywords.
/// </summary>
public sealed class KeywordsPageTests : IntegrationTest
{
    /// <summary>Alice may change the keywords in shared, but not see hidden.md, nor change those of seen.md; bob may see them.</summary>
    public KeywordsPageTests(NotesAppFactory app) : base(app)
    {
        foreach (string name in new[] { "open.md", "hidden.md", "seen.md" })
            _ = Tree.File("shared/" + name, name);
        Tree.Perms("shared", Cfg.PermsText(Cfg.Perms(keywordsAllow: ["u:alice"], keywordsReadonly: ["u:bob"], configAllow: ["u:carol"]),
            ("hidden.md", Cfg.Perms(rwDeny: ["u:alice"])), ("seen.md", Cfg.Perms(keywordsReadonly: ["u:alice"]))));
        Tree.Keywords("shared", Saved);
    }

    private static readonly string Saved = Cfg.Keywords("\"keywords\": [{ \"name\": \"@shared\" }]",
        ("open.md", "{ \"name\": \"@open\" }"), ("hidden.md", "{ \"name\": \"@secret\" }"), ("seen.md", "{ \"name\": \"@seen\" }")).Replace("\r\n", "\n");

    private async Task<string> ShownAsync(TestUser user, string address)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address + "?keywords");
        await AssertStatus(HttpStatusCode.OK, response);
        Match options = Regex.Match(await BodyOf(response), @"<script type=""application/json""\s+id=""config-editor-options"">(.*?)</script>", RegexOptions.Singleline);
        return JsonDocument.Parse(options.Groups[1].Value).RootElement.GetProperty("contents").GetString()!;
    }

    private Task<HttpResponseMessage> SaveAsync(TestUser user, string address, string text) => Client.PostAsync(user, address + "?keywords", text);

    private async Task<string> RefusedAsync(HttpStatusCode status, TestUser user, string address, string text)
    {
        string before = Tree.Snapshot();
        HttpResponseMessage response = await SaveAsync(user, address, text);
        await AssertStatus(status, response);
        Assert.Equal(before, Tree.Snapshot());
        return await BodyOf(response);
    }

    [Theory]
    [InlineData("/shared")]
    [InlineData("/shared/open.md")]
    public async Task Who_has_it_is_up_to_the_permissions(string address)
    {
        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
            Assert.Contains("id=\"save-button\"", await BodyOf(await Client.GetAsync(user, address + "?keywords")));

        Assert.DoesNotContain("id=\"save-button\"", await BodyOf(await Client.GetAsync(Users.Bob, address + "?keywords")));
        _ = await RefusedAsync(HttpStatusCode.Forbidden, Users.Bob, address, "{}");
        foreach (TestUser user in new[] { Users.Carol, Users.Anonymous })
        {
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(user, address + "?keywords"));
            _ = await RefusedAsync(HttpStatusCode.NotFound, user, address, "{}");
        }
        // The dialog leads to it
        Assert.Contains($"href=\"{address}?keywords\"", await BodyOf(await Client.GetAsync(Users.Bob, address + "?fragment=keywords")));
        // Where the server keeps its files is for admins
        Assert.DoesNotContain("config-physical-path", await BodyOf(await Client.GetAsync(Users.Alice, address + "?keywords")));
    }

    [Fact]
    public async Task Admins_edit_the_whole_file()
    {
        Assert.Equal(Saved, await ShownAsync(Users.Admin, "/shared"));

        string changed = Saved.Replace("@secret", "@changed").Replace("\"files\"", "// ours\n    \"files\"");
        HttpResponseMessage response = await SaveAsync(Users.Admin, "/shared", changed);

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal(changed, await BodyOf(response));
        Assert.Equal(changed, Tree.ReadKeywords("shared"));
    }

    [Fact]
    public async Task Files_that_a_user_can_not_see_are_left_out_and_stay_as_they_are()
    {
        string shown = await ShownAsync(Users.Alice, "/shared");
        Assert.Contains("@open", shown);
        Assert.DoesNotContain("hidden.md", shown);
        Assert.DoesNotContain("@secret", shown);
        Assert.DoesNotContain("seen.md", shown); // (she can't change its keywords)

        HttpResponseMessage response = await SaveAsync(Users.Alice, "/shared", shown.Replace("@open", "@opened"));

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.DoesNotContain("hidden.md", await BodyOf(response));
        string saved = Tree.ReadKeywords("shared")!;
        foreach (string text in new[] { "@shared", "@opened", "hidden.md", "@secret", "seen.md", "@seen" })
            Assert.Contains(text, saved);
        // Without any files in it, they stay too
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/shared", Cfg.Keywords("\"keywords\": []").Replace("\"files\": []", "\"default\": null")));
        Assert.DoesNotContain("open.md", Tree.ReadKeywords("shared"));
        Assert.Contains("@secret", Tree.ReadKeywords("shared"));
    }

    [Fact]
    public async Task A_file_that_is_hidden_is_refused_like_one_that_is_not_there()
    {
        async Task<string> Refusal(string name)
            => await RefusedAsync(HttpStatusCode.BadRequest, Users.Alice, "/shared", Cfg.Keywords("", (name, "{ \"name\": \"@x\" }")));

        Assert.Equal(await Refusal("missing.md"), (await Refusal("hidden.md")).Replace("hidden", "missing"));
        // One that was in it may stay when its file is gone
        File.Delete(Tree.Physical("shared/open.md"));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/shared", await ShownAsync(Users.Alice, "/shared") + "\n"));
    }

    [Theory]
    [InlineData("{ \"keywords\": [] }")]
    [InlineData("{ \"version\": \"99.0.0\" }")]
    [InlineData("nonsense")]
    public async Task What_is_not_valid_changes_nothing(string text) => await RefusedAsync(HttpStatusCode.BadRequest, Users.Alice, "/shared", text);

    [Fact]
    public async Task The_same_is_checked_as_in_the_dialog()
    {
        foreach (string settings in new[] { "\"keywords\": [{ \"name\": \"C#\" }]", "\"keywords\": [{ \"name\": \"a$b\" }]", "\"includeFrom\": [{ \"path\": \"/nowhere\" }]" })
            _ = await RefusedAsync(HttpStatusCode.BadRequest, Users.Alice, "/shared", Cfg.Keywords(settings));
        _ = await RefusedAsync(HttpStatusCode.BadRequest, Users.Alice, "/shared/open.md", "{ \"name\": \"x\" }");
        _ = await RefusedAsync(HttpStatusCode.BadRequest, Users.Alice, "/shared/open.md", "{ \"keywords\": [{ \"name\": \"a b\" }] }");
    }

    [Fact]
    public async Task A_file_has_its_own_entry()
    {
        Assert.DoesNotContain("open.md", await ShownAsync(Users.Alice, "/shared/open.md"));

        const string Body = "{\n    // mine\n    \"keywords\": [{ \"name\": \"@mine\" }]\n}\n";
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/shared/open.md", Body));
        Assert.Contains("@mine", await ShownAsync(Users.Alice, "/shared/open.md"));
        Assert.Contains("// mine", await ShownAsync(Users.Alice, "/shared/open.md"));
        Assert.Contains("@secret", Tree.ReadKeywords("shared"));

        // It goes with its last keyword
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/shared/open.md", "{ \"keywords\": [] }"));
        Assert.DoesNotContain("open.md", Tree.ReadKeywords("shared"));
    }

    [Fact]
    public async Task One_with_nothing_in_it_is_not_written()
    {
        _ = Tree.Dir("shared/sub");
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/shared/sub", await ShownAsync(Users.Alice, "/shared/sub")));
        Assert.Null(Tree.ReadKeywords("shared/sub"));
    }

    [Theory]
    [InlineData("{ \"version\": \"1.0.0\", \"keywords\": [ secret.md")]
    [InlineData("{ \"version\": \"1.2.0\", \"files\": [], \"fils\": [{ \"name\": \"secret.md\" }] }")]
    [InlineData("{ \"version\": \"1.2.0\", \"files\": [{ \"name\": \"secret.md\", \"keywords\": [{ \"name\": \"C#\" }] }] }")]
    public async Task One_that_is_not_valid_is_only_shown_to_admins_who_can_put_it_right(string text)
    {
        Tree.Keywords("shared", text);

        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/shared?keywords"));
        Assert.DoesNotContain("secret", page);
        Assert.Contains("config-warning", page);
        Assert.DoesNotContain("id=\"save-button\"", page);
        Assert.DoesNotContain("secret", await RefusedAsync(HttpStatusCode.Conflict, Users.Alice, "/shared", Cfg.Keywords("")));

        Assert.Equal(text, await ShownAsync(Users.Admin, "/shared"));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Admin, "/shared", Saved));
        Assert.Equal(Saved, Tree.ReadKeywords("shared"));
    }

    [Fact]
    public async Task An_earlier_state_has_none()
        => Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Admin, "/shared?keywords&before=2020-01-01T00:00:00Z")).StatusCode);

    [Fact]
    public async Task What_is_saved_counts_at_once()
    {
        _ = Tree.File("shared/page.md", "Ask @now");
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "/shared/open.md", "{ \"keywords\": [{ \"name\": \"@now\" }] }"));
        Assert.Contains("href=\"/shared/open.md\" class=\"reference\"", await BodyOf(await Client.GetAsync(Users.Alice, "/shared/page.md")));
    }
}
