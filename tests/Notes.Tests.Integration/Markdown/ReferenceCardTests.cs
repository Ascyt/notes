using System.Net;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>What the card of a reference shows (<c>?card</c>), and to whom (docs/usage/references.md, The card).</summary>
public sealed class ReferenceCardTests(NotesAppFactory app) : PasswordTest(app)
{
    private async Task<string> CardOf(string address, TestUser? user = null)
    {
        HttpResponseMessage response = await Client.GetAsync(user ?? Users.Alice, address);
        await AssertStatus(HttpStatusCode.OK, response);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await BodyOf(response);
    }

    [Fact]
    public async Task A_markdown_file_is_rendered_without_the_page_around_it()
    {
        Tree.File("docs/shop.md", "# Shop\n\nSee **this** and ./a.md\n\n<script>alert(1)</script>");

        string card = await CardOf("/docs/shop.md?card");

        Assert.Contains("<strong>this</strong>", card);
        Assert.Contains("<a href=\"/docs/a.md\" class=\"reference\">./a.md</a>", card);
        Assert.DoesNotContain("<script", card);
        Assert.DoesNotContain("<html", card);
        Tree.File("docs/empty.md", "");
        Assert.Contains("This file is empty.", await CardOf("/docs/empty.md?card"));
    }

    [Fact]
    public async Task A_section_is_shown_alone()
    {
        Tree.File("docs/shop.md", "# Shop\n\nintro\n\n## Prices\n\nten\n\n### Old\n\nnine\n\n## Hours {#open}\n\nalways\n\n> # Quoted\n> said");

        string prices = await CardOf("/docs/shop.md?card=prices");
        Assert.Contains("Prices", prices);
        Assert.Contains("ten", prices);
        Assert.Contains("nine", prices);
        Assert.DoesNotContain("intro", prices);
        Assert.DoesNotContain("always", prices);
        Assert.Contains("always", await CardOf("/docs/shop.md?card=open"));
        Assert.Contains("said", await CardOf("/docs/shop.md?card=quoted"));
        // One it doesn't have
        Assert.Contains("intro", await CardOf("/docs/shop.md?card=gone"));
    }

    [Fact]
    public async Task Of_a_field_only_its_values_are_shown()
    {
        Tree.File("docs/john.md", "# John\n\nphone:: *123*\nborn:: 1990\n\ntext\n\nPhone::\n- 456\n::");

        string card = await CardOf("/docs/john.md?card=phone");

        Assert.Contains("<p><em>123</em></p>", card);
        Assert.Contains("456", card);
        foreach (string other in new[] { "John", "1990", "text", "phone<" })
            Assert.DoesNotContain(other, card);
    }

    [Fact]
    public async Task No_more_is_sent_of_a_long_file_than_could_be_seen()
    {
        Tree.File("docs/long.md", string.Concat(Enumerable.Range(0, 20_000).Select(i => $"line {i}\n\n")));

        string card = await CardOf("/docs/long.md?card");

        Assert.Contains("line 0", card);
        Assert.True(card.Length < 40_000, $"{card.Length} characters");
    }

    [Fact]
    public async Task Pictures_and_videos_have_one_and_nothing_else()
    {
        foreach (string name in new[] { "p.png", "v.mp4", "s.mp3", "d.pdf", "c.cs" })
            Tree.File("docs/" + name, "x");

        Assert.Contains("<img src=\"?raw\" alt=\"p.png\"", await CardOf("/docs/p.png?card"));
        Assert.Contains("<video src=\"?raw\"", await CardOf("/docs/v.mp4?card"));
        foreach (string other in new[] { "/docs/s.mp3", "/docs/d.pdf", "/docs/c.cs", "/docs", "/docs/gone.md" })
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, other + "?card"));

        // (And so their references are links)
        Tree.File("docs/page.md", "./p.png ./v.mp4 ./s.mp3 ./d.pdf");
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md"));
        Assert.Contains("<a href=\"/docs/p.png\" class=\"reference\">", page);
        Assert.Contains("<a href=\"/docs/v.mp4\" class=\"reference\">", page);
        Assert.Contains("<a href=\"/docs/s.mp3\">", page);
        Assert.Contains("<a href=\"/docs/d.pdf\">", page);
    }

    [Fact]
    public async Task It_is_only_for_who_may_open_the_entry()
    {
        Tree.File("vault/plan.md", "the plan");

        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Admin, "/vault/plan.md?card"));
        HttpResponseMessage page = await Client.GetAsync(Users.Alice, "/vault/plan.md");
        HttpResponseMessage card = await Client.GetAsync(Users.Alice, "/vault/plan.md?card");
        Assert.Equal(page.StatusCode, card.StatusCode);
        Assert.False(card.IsSuccessStatusCode);
        Assert.DoesNotContain("the plan", await BodyOf(card));
    }

    [Fact]
    public async Task Behind_a_password_what_is_there_and_what_is_not_are_the_same()
    {
        HttpResponseMessage locked = await Client.GetAsync(Users.Alice, "/safe/inside.md?card");
        HttpResponseMessage missing = await Client.GetAsync(Users.Alice, "/safe/missing.md?card");

        await AssertStatus(HttpStatusCode.Forbidden, locked);
        Assert.Equal(locked.StatusCode, missing.StatusCode);
        Assert.Equal(await BodyOf(locked), await BodyOf(missing));
        Assert.Equal(locked.Headers.Select(header => header.Key).Order(), missing.Headers.Select(header => header.Key).Order());
        Assert.Contains("secret text", await BodyOf(await GetWithPasswordAsync(Users.Alice, "/safe/inside.md?card", SafePassword)));
    }
}
