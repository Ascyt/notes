using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notes.Tests.Integration.History;

namespace Notes.Tests.Integration.Markdown;

/// <summary>A file as Markdown for elsewhere (<c>?commonMark</c>): who gets it, and what is in it for them.</summary>
public sealed class CommonMarkPageTests(NotesAppFactory app) : HistoryStateTest(app)
{
    /// <summary>What the editor of the page shows.</summary>
    private static string TextOn(string page)
    {
        using JsonDocument options = JsonDocument.Parse(Regex.Match(page, "id=\"file-editor-options\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value);
        Assert.False(options.RootElement.GetProperty("canWrite").GetBoolean());
        return options.RootElement.GetProperty("contents").GetString()!;
    }

    private async Task<string> TranslatedAsync(string markdown, TestUser? user = null, string path = "docs/page.md")
    {
        _ = Tree.File(path, markdown);
        return TextOn(await BodyOf(await Client.GetAsync(user ?? Users.Alice, $"/{path}?commonMark")));
    }

    [Fact]
    public async Task The_page_shows_it_read_only_and_changes_nothing()
    {
        _ = Tree.File("docs/page.md", ". ==one==\n. two");
        string before = Tree.Snapshot();

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md?commonMark"));

        Assert.Equal("1. <mark>one</mark>\n2. two", TextOn(body));
        Assert.Contains("id=\"copy-all-button\"", body);
        Assert.Contains("id=\"preview-button\"", body);
        Assert.DoesNotContain("id=\"save-button\"", body);
        Assert.DoesNotContain("id=\"autosave-button\"", body);
        Assert.DoesNotContain("id=\"commonmark-button\"", body);
        Assert.Equal(before, Tree.Snapshot());
    }

    [Theory]
    [InlineData("/docs/a.md")]
    [InlineData("/docs/a.md?edit")]
    public async Task A_markdown_file_and_its_editor_lead_to_it(string address)
        => Assert.Contains("id=\"commonmark-button\"", await BodyOf(await Client.GetAsync(Users.Alice, address)));

    [Theory]
    [InlineData("/docs?commonMark", HttpStatusCode.NotFound)]
    [InlineData("/docs/plain.txt?commonMark", HttpStatusCode.NotFound)]
    [InlineData("/docs/missing.md?commonMark", HttpStatusCode.NotFound)]
    [InlineData("/vault/secret.md?commonMark", HttpStatusCode.NotFound)]
    [InlineData("/mixed/locked.md?commonMark", HttpStatusCode.Forbidden)]
    [InlineData("/docs/a.md?commonMark&raw", HttpStatusCode.BadRequest)]
    [InlineData("/docs/a.md?commonMark&preferences", HttpStatusCode.BadRequest)]
    public async Task Only_of_a_markdown_file_that_may_be_read(string address, HttpStatusCode expected)
    {
        _ = Tree.File("docs/plain.txt", "text");
        await AssertStatus(expected, await Client.GetAsync(Users.Alice, address));
    }

    [Fact]
    public async Task It_has_what_the_reader_may_see()
    {
        _ = Tree.File("team/plan.md", "The [plan](sub/c.md) ==now==");
        const string markdown = "./a.md ../team/plan.md:inplace ../vault/secret.md:inplace";

        string forAlice = await TranslatedAsync(markdown);
        Assert.Matches(@"^\[\./a\.md\]\(https?://[^/]+/docs/a\.md\) The \[plan\]\(https?://[^/]+/team/sub/c\.md\) <mark>now</mark> \.\./vault/secret\.md:inplace$", forAlice);

        string forAnonymous = await TranslatedAsync(markdown, Users.Anonymous);
        Assert.EndsWith(") ../team/plan.md:inplace ../vault/secret.md:inplace", forAnonymous);
    }

    [Fact]
    public async Task One_that_cant_be_translated_says_why()
    {
        _ = Tree.File("docs/deep.md", string.Concat(Enumerable.Repeat("> ", 300)) + "x");

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/deep.md?commonMark"));

        Assert.Contains("id=\"not-translated\"", body);
        Assert.DoesNotContain("id=\"editor\"", body);
        Assert.DoesNotContain("id=\"copy-all-button\"", body);
    }

    [Fact]
    public async Task An_earlier_state_is_translated_as_it_was()
    {
        SetRoot(historyAllow: ["g:team"]);
        _ = Tree.File("docs/a.md", ". then ![i](i.png)");
        DateTimeOffset then = CommitNow();
        _ = Tree.File("docs/a.md", ". now");
        _ = CommitNow();

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md?commonMark&" + At(then)));

        Assert.Matches(@"^1\. then !\[i\]\(https?://[^/]+/docs/i\.png\?raw&before=[^)]+\)$", TextOn(body));
        Assert.Contains("id=\"history-card\"", body);
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs?commonMark&" + At(then)));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/docs/a.md?commonMark&raw&" + At(then)));
    }

    // ---- A text that isn't saved

    [Fact]
    public async Task What_is_not_saved_is_translated_and_stays_unsaved()
    {
        string before = Tree.Snapshot();

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/a.md?commonMark", ". not <b>saved</b>");

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal("1. not \\<b>saved\\</b>", await BodyOf(response));
        Assert.Equal("text/plain", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task What_is_not_saved_and_cant_be_translated_says_why()
        => await AssertStatus(HttpStatusCode.UnprocessableEntity,
            await Client.PostAsync(Users.Alice, "/docs/a.md?commonMark", string.Concat(Enumerable.Repeat("> ", 300)) + "x"));

    [Theory]
    [InlineData("/mixed/view.md?commonMark", HttpStatusCode.Forbidden)]
    [InlineData("/docs?commonMark", HttpStatusCode.NotFound)]
    [InlineData("/docs/missing.md?commonMark", HttpStatusCode.NotFound)]
    [InlineData("/vault/secret.md?commonMark", HttpStatusCode.NotFound)]
    public async Task What_is_not_saved_only_of_a_file_that_may_be_written(string address, HttpStatusCode expected)
        => await AssertStatus(expected, await Client.PostAsync(Users.Alice, address, "x"));
}
