using System.Text.RegularExpressions;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>Which ordinary links of a Markdown file, and which of the breadcrumb, have a card (docs/usage/references.md, Links).</summary>
public sealed class LinkCardTests(NotesAppFactory app) : PasswordTest(app)
{
    /// <summary>Whether the link that is all of a file in <c>docs</c> has a card.</summary>
    private async Task<bool> HasCardAsync(string markdown, TestUser? user = null)
    {
        Tree.File("docs/links.md", markdown);
        string body = await BodyOf(await Client.GetAsync(user ?? Users.Alice, "/docs/links.md"));
        string shown = Regex.Match(body, "<!--block--><p[^>]*>(.*?)</p>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("<a", shown);
        return shown.Contains("data-card=\"true\"", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[x](./a.md)")]
    [InlineData("[x](a.md)")]
    [InlineData("[x](/docs/a.md#part)")]
    [InlineData("[x](<./with space.md>)")]
    [InlineData("[x](./with%20space.md)")]
    [InlineData("[x](./nested)")]
    [InlineData("[x](/)")]
    [InlineData("[x][to]\n\n[to]: ./a.md")]
    [InlineData("./a.md:link")]
    public async Task A_link_to_an_entry_has_one(string markdown)
    {
        Tree.File("docs/with space.md", "x");
        Assert.True(await HasCardAsync(markdown));
    }

    [Theory]
    [InlineData("[x](./missing.md)")]
    [InlineData("[x](./code.cs)")]
    [InlineData("[x](/vault/secret.md)")] // hidden
    [InlineData("[x](/mixed/locked.md)")]
    [InlineData("[x](/safe/inside.md)")]  // locked by a password
    [InlineData("[x](#part)")]
    [InlineData("[x](./a.md?history)")]
    [InlineData("[x](../../a.md)")]
    [InlineData("[x](//docs/a.md)")]
    [InlineData("[x](https://example.com/docs/a.md)")]
    [InlineData("[x](./missing.md){data-card=true}")]
    public async Task Any_other_link_has_none(string markdown)
    {
        Tree.File("docs/code.cs", "x");
        Assert.False(await HasCardAsync(markdown));
    }

    [Fact]
    public async Task Readers_who_may_open_different_entries_do_not_share_it()
    {
        Assert.True(await HasCardAsync("[x](/vault/secret.md)", Users.Admin));
        Assert.False(await HasCardAsync("[x](/vault/secret.md)"));
        Assert.True(await HasCardAsync("[x](/vault/secret.md)", Users.Admin));
    }

    [Fact]
    public async Task Switched_off_there_is_none_at_links_and_in_the_breadcrumb()
    {
        Tree.File("docs/off/in/john.md", "# John");
        Assert.True(await HasCardAsync("[x](./off/in/john.md)"));
        Assert.Equal(["true", "true", "true"], await CardsOfBreadcrumbAsync("/docs/off/in/john.md", "/docs", "/docs/off", "/docs/off/in"));

        await AssertStatus(System.Net.HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/off?preferences", """{ "showInCard": false }"""));

        Assert.False(await HasCardAsync("[x](./off/in/john.md)"));
        Assert.Equal(["true", "false", "false"], await CardsOfBreadcrumbAsync("/docs/off/in/john.md", "/docs", "/docs/off", "/docs/off/in"));
    }

    [Fact]
    public async Task The_way_up_and_the_way_back_in_the_toolbar_have_that_of_where_they_lead()
    {
        Assert.Equal("true", await CardOfButtonAsync("/docs/a.md", "up-button"));
        Assert.Equal("true", await CardOfButtonAsync("/docs/a.md?preferences", "back-button"));
        Assert.Equal("true", await CardOfButtonAsync("/docs/a.md?edit", "preview-button"));
        Tree.File("docs/code.cs", "x");
        Assert.Equal("false", await CardOfButtonAsync("/docs/code.cs?preferences", "back-button"));
        // Nothing is above it
        Assert.Equal("", await CardOfButtonAsync("/", "up-button"));

        await AssertStatus(System.Net.HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "showInCard": false }"""));
        Assert.Equal("false", await CardOfButtonAsync("/docs/a.md", "up-button"));
    }

    private async Task<string> CardOfButtonAsync(string page, string id)
        => Regex.Match(await BodyOf(await Client.GetAsync(Users.Alice, page)), $"<a id=\"{id}\"[^>]*data-card=\"([a-z]*)\"").Groups[1].Value;

    private async Task<string[]> CardsOfBreadcrumbAsync(string page, params string[] addresses)
    {
        string body = await BodyOf(await Client.GetAsync(Users.Alice, page));
        return [.. addresses.Select(address => Regex.Match(body,
            $"data-address=\"{Regex.Escape(address)}\">\\s*<a [^>]*data-card=\"([a-z]*)\"").Groups[1].Value)];
    }
}
