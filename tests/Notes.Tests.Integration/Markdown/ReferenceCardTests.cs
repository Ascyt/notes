using System.Net;
using System.Text.RegularExpressions;
using Notes.Tests.Integration.Passwords;
using Notes.Tests.Integration.Runner;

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
    public async Task Pictures_and_videos_have_one_and_other_files_do_not()
    {
        foreach (string name in new[] { "p.png", "v.mp4", "s.mp3", "d.pdf", "c.cs" })
            Tree.File("docs/" + name, "x");

        Assert.Contains("<img src=\"?raw\" alt=\"p.png\"", await CardOf("/docs/p.png?card"));
        Assert.Contains("<video src=\"?raw\"", await CardOf("/docs/v.mp4?card"));
        foreach (string other in new[] { "/docs/s.mp3", "/docs/d.pdf", "/docs/c.cs", "/docs/gone.md" })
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
    public async Task Of_a_directory_what_the_user_may_open_in_it_is_listed()
    {
        Tree.File("docs/people/john.md", "# John Doe");
        Tree.File("docs/people/city.png", "x");
        Tree.Dir("docs/people/family");
        Tree.Dir("docs/none");

        string card = await CardOf("/docs/people?card");

        int family = card.IndexOf("family", StringComparison.Ordinal), john = card.IndexOf("John Doe", StringComparison.Ordinal);
        Assert.True(family >= 0 && family < john && john < card.IndexOf("city.png", StringComparison.Ordinal), card);
        Assert.Contains("nothing in it to show", await CardOf("/docs/none?card"));
        // (And so a reference to it has one, but it can't be put in place)
        Tree.File("docs/page.md", "./people ./people:inplace");
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md"));
        Assert.Contains("<a href=\"/docs/people\" class=\"reference\">./people</a> <a href=\"/docs/people\" data-card=\"true\">./people</a>", page);
    }

    [Fact]
    public async Task What_is_locked_in_a_directory_is_not_even_counted()
    {
        // (The listing of the root has the names of what alice may not open)
        string root = await CardOf("/?card");

        Assert.Contains("docs", root);
        Assert.DoesNotContain("vault", root);
        Assert.DoesNotContain("safe", root);
        Assert.Contains("vault", await CardOf("/?card", Users.Admin));
    }

    [Fact]
    public async Task A_directory_as_long_as_can_be_sends_no_more_than_could_be_seen()
    {
        for (int i = 0; i < 60; i++)
            Tree.File($"docs/many/{i:00}.md", "x");

        Assert.Equal(30, (await CardOf("/docs/many?card")).Split("<li>").Length - 1);
    }

    [Fact]
    public async Task The_names_in_a_listing_the_runner_and_recently_opened_say_whether_there_is_one()
    {
        Tree.File("docs/some/john.md", "# John");
        Tree.File("docs/some/code.cs", "x");
        Tree.File("docs/some/p.png", "x");
        Tree.Dir("docs/some/more");

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/some"));

        Assert.Equal("true", CardOfLink(listing, "/docs/some/john.md"));
        Assert.Equal("false", CardOfLink(listing, "/docs/some/code.cs"));
        Assert.Equal("true", CardOfLink(listing, "/docs/some/p.png"));
        Assert.Equal("true", CardOfLink(listing, "/docs/some/more"));
        RunnerAnswer runner = await RunnerAnswer.ReadAsync(await Client.GetAsync(Users.Alice, "/docs?runner=some/"), Cancellation);
        Assert.Equal([("code.cs", false), ("john.md", true), ("more", true), ("p.png", true)],
            runner.Results.Select(result => (result.Name, result.HasCard)).OrderBy(result => result.Name, StringComparer.Ordinal));
        // One that a password locks has none
        RunnerAnswer root = await RunnerAnswer.ReadAsync(await Client.GetAsync(Users.Alice, "/docs?runner=/safe"), Cancellation);
        Assert.False(root.Results[0].HasCard);
    }

    [Fact]
    public async Task It_can_be_switched_off_for_a_directory_and_by_the_user()
    {
        Tree.File("docs/off/john.md", "# John");
        Tree.File("docs/page.md", "./off/john.md");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/off?preferences", """{ "showInCard": false }"""));

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/off/john.md?card"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/off?card"));
        Assert.Equal("false", CardOfLink(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/off")), "/docs/off/john.md"));
        Assert.Contains("<a href=\"/docs/off/john.md\">", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md")));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/page.md?card"));
        // Only for alice
        Assert.Contains("John", await CardOf("/docs/off/john.md?card", Users.Bob));
        Assert.Contains("class=\"reference\"", await BodyOf(await Client.GetAsync(Users.Bob, "/docs/page.md")));
    }

    /// <summary>What the link to the address says about its card.</summary>
    private static string CardOfLink(string html, string address)
        => Regex.Match(html, $"<a\\s[^<]*?href=\"{Regex.Escape(address)}\"[^<]*?data-card=\"(?<card>[^\"]*)\"").Groups["card"].Value;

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
