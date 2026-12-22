using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Notes.Features.Markdown;
using Notes.Features.Markdown.Preview.Live;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>Where references to a path lead, for who reads them (security specification, References).</summary>
public sealed class PathReferenceAccessTests(NotesAppFactory app) : PasswordTest(app)
{
    /// <summary>What a file in <c>docs</c> with only this text shows.</summary>
    private async Task<string> ShownAsync(TestUser user, string markdown)
    {
        _ = Tree.File("docs/references.md", markdown);
        string body = await BodyOf(await Client.GetAsync(user, "/docs/references.md"));
        return Regex.Match(body, @"<!--block--><p[^>]*>(.*?)</p>", RegexOptions.Singleline).Groups[1].Value;
    }

    private static string Red(string written) => $"<span class=\"reference-not-found\">{written}</span>";

    private static string Link(string address, string written) => $"<a href=\"{address}\">{written}</a>";

    private static string Card(string address, string written) => $"<a href=\"{address}\" class=\"reference\">{written}</a>";

    [Theory]
    [InlineData("./a.md", "/docs/a.md")]
    [InlineData("./NESTED/B.md#part", "/docs/nested/b.md#user-content-part")]
    [InlineData("./a.md#user-content-part", "/docs/a.md#user-content-part")]
    [InlineData("../team/plan.md", "/team/plan.md")]
    [InlineData("/readme.md", "/readme.md")]
    public async Task A_path_leads_to_its_entry_from_the_directory_of_the_file(string path, string address)
        => Assert.Equal(Card(address, path), await ShownAsync(Users.Alice, path));

    [Fact]
    public async Task Only_markdown_and_media_have_a_card()
    {
        _ = Tree.File("docs/picture.png", "x");
        _ = Tree.File("docs/code.cs", "x");

        Assert.Equal(Card("/docs/picture.png", "./picture.png"), await ShownAsync(Users.Alice, "./picture.png"));
        Assert.Equal(Link("/docs/code.cs", "./code.cs"), await ShownAsync(Users.Alice, "./code.cs"));
        Assert.Equal(Link("/docs/nested", "./nested"), await ShownAsync(Users.Alice, "./nested"));
        Assert.Equal(Link("/", "../"), await ShownAsync(Users.Alice, "../"));
    }

    [Theory]
    [InlineData("./missing.md")]        // nothing there
    [InlineData("/vault")]              // known, can't be opened
    [InlineData("/vault/secret.md")]    // hidden
    [InlineData("/vault/missing.md")]
    [InlineData("/mixed/locked.md")]
    [InlineData("/vault/pw/x.md")]      // has a password, but can't be opened with it either
    [InlineData("/vault/pw/missing.md")]
    [InlineData("/.perms.json")]
    [InlineData("/_/history")]
    [InlineData("../../x.md")]
    public async Task What_may_not_be_opened_looks_like_what_is_not_there(string path)
        => Assert.Equal(Red(path), await ShownAsync(Users.Alice, path));

    [Fact]
    public async Task Each_reader_gets_what_they_may_open()
    {
        const string text = "/vault/secret.md /team/plan.md";

        Assert.Equal(Red("/vault/secret.md") + " " + Card("/team/plan.md", "/team/plan.md"), await ShownAsync(Users.Alice, text));
        Assert.Equal(Card("/vault/secret.md", "/vault/secret.md") + " " + Card("/team/plan.md", "/team/plan.md"), await ShownAsync(Users.Carol, text));
        Assert.Equal(Red("/vault/secret.md") + " " + Red("/team/plan.md"), await ShownAsync(Users.Bob, text));
        Assert.Equal(Red("/vault/secret.md") + " " + Red("/team/plan.md"), await ShownAsync(Users.Anonymous, text));
    }

    [Theory]
    [InlineData("/safe")]
    [InlineData("/safe/inside.md")]
    [InlineData("/safe/INSIDE.md")]         // (not corrected: it would tell that it is there)
    [InlineData("/safe/missing.md")]
    [InlineData("/safe/missing/deep.md")]
    [InlineData("/papers/pw.md")]
    public async Task What_only_a_password_locks_is_a_link_whether_or_not_it_is_there(string path)
        => Assert.Equal(Link(path, path), await ShownAsync(Users.Alice, path));

    [Fact]
    public async Task With_the_password_it_is_shown_as_what_it_is()
    {
        _ = Tree.File("docs/references.md", "/safe/inside.md /safe/missing.md");

        string body = await BodyOf(await WithPasswordAsync(Users.Alice, HttpMethod.Get, "/docs/references.md", SafePassword));

        Assert.Contains(Card("/safe/inside.md", "/safe/inside.md") + " " + Red("/safe/missing.md"), body);
    }

    [Fact]
    public async Task A_short_name_leads_to_its_target()
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""
            { "redirects": { "plan": "/team/plan.md", "hidden": "/vault/secret.md", "site": "https://example.com/", "edit": "a.md?edit" } }
            """);
        Tree.Config("docs", config.ToJsonString());

        Assert.Equal(Card("/team/plan.md", "./plan"), await ShownAsync(Users.Alice, "./plan"));
        Assert.Equal(Red("./hidden"), await ShownAsync(Users.Alice, "./hidden"));
        Assert.Equal(Link("/docs/site", "./site"), await ShownAsync(Users.Alice, "./site"));
        Assert.Equal(Link("/docs/a.md?edit", "./edit"), await ShownAsync(Users.Alice, "./edit"));
    }

    [Fact]
    public async Task Only_so_many_paths_of_a_text_are_looked_up()
    {
        string many = string.Join(' ', Enumerable.Range(0, MarkdownPreviews.MostPaths).Select(i => $"./missing{i}.md"));

        string shown = await ShownAsync(Users.Alice, many + " ./a.md");

        Assert.Equal(MarkdownPreviews.MostPaths, shown.Split("reference-not-found").Length - 1);
        Assert.EndsWith(" ./a.md", shown);
    }

    [Fact]
    public async Task An_open_page_is_sent_the_references_as_its_reader_sees_them()
    {
        _ = Tree.File("docs/references.md", "before");
        await using LiveClient alice = await LiveClient.ConnectAsync(App, Users.Alice, [LivePreviews.MessageName], Cancellation, entryPath: "docs/references.md");
        await using LiveClient carol = await LiveClient.ConnectAsync(App, Users.Carol, [LivePreviews.MessageName], Cancellation, entryPath: "docs/references.md");
        foreach (LiveClient page in new[] { alice, carol })
            _ = await page.InvokeAsync("WatchPreview", [MarkdownRenderer.Render("before", "localhost").Version], Cancellation);

        _ = await Client.SendAsync(Users.Alice, HttpMethod.Post, "/docs/references.md",
            new StringContent("/vault/secret.md", System.Text.Encoding.UTF8, "text/plain"));

        static string Inserted(JsonElement change) => change.GetProperty("insert").EnumerateArray().Single().GetString()!;
        Assert.Contains(Red("/vault/secret.md"), Inserted(await alice.WaitForAsync(LivePreviews.MessageName, _ => true, Cancellation)));
        Assert.Contains(Card("/vault/secret.md", "/vault/secret.md"),
            Inserted(await carol.WaitForAsync(LivePreviews.MessageName, _ => true, Cancellation)));
    }
}
