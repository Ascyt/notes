using System.Text.Json;
using System.Text.RegularExpressions;
using Notes.Features.Markdown.Preview.Live;
using Notes.Features.Markdown.References;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>Files that are put in place in another one (docs/usage/references.md, In place), and who gets to see them.</summary>
public sealed class InplaceTests(NotesAppFactory app) : PasswordTest(app)
{
    private const string Page = "docs/page.md";

    /// <summary>The rendered file, as it is or with the text.</summary>
    private async Task<string> ShownAsync(string? markdown = null, TestUser? user = null)
    {
        if (markdown is not null)
            _ = Tree.File(Page, markdown);
        string body = await BodyOf(await Client.GetAsync(user ?? Users.Alice, "/" + Page));
        return Regex.Match(body, "<article id=\"markdown-preview\"[^>]*>(.*?)</article>", RegexOptions.Singleline).Groups[1].Value;
    }

    /// <summary>The same without where the blocks are written.</summary>
    private async Task<string> ShownWithoutPlacesAsync(string? markdown = null, TestUser? user = null)
        => Regex.Replace(await ShownAsync(markdown, user), " data-(source|inplace)-[a-z]+=\"[^\"]*\"", "");

    private static string Link(string address, string written) => $"<a href=\"{address}\">{written}</a>";
    /// <summary>One to an entry that has a card, which it shows as well.</summary>
    private static string LinkWithCard(string address, string written) => $"<a href=\"{address}\" data-card=\"true\">{written}</a>";

    [Fact]
    public async Task The_text_takes_the_place_of_the_reference()
    {
        _ = Tree.File("docs/price.md", "\r\n12 *€*\r\n\r\n");

        Assert.Contains("<p>It costs 12 <em>€</em>.</p>", await ShownWithoutPlacesAsync("It costs <./price.md:inplace>."));
        Assert.Contains("<p>It costs 12 <em>€</em>, more</p>", await ShownWithoutPlacesAsync("It costs ./price.md:inplace, more"));
        Assert.Contains("<p>It costs 12 <em>€</em>.</p>", await ShownWithoutPlacesAsync("It costs [the price](./price.md:inplace)."));
        Assert.Contains("./price.md</a>:inplace2", await ShownWithoutPlacesAsync("<./price.md>:inplace2"));
    }

    [Fact]
    public async Task It_is_as_if_it_had_been_written_there()
    {
        _ = Tree.File("docs/rows.md", "| 1 | 2 |\n| 3 | 4 |\n");
        string table = await ShownWithoutPlacesAsync("| a | b |\n|---|---|\n./rows.md:inplace\n| 5 | 6 |");
        Assert.Equal(4, table.Split("<tr>").Length - 1);

        _ = Tree.File("docs/code.md", "```\ncode");
        Assert.Matches("<code>code\\s+# after\\s+</code>", await ShownWithoutPlacesAsync("./code.md:inplace\n# after"));

        // Not in code
        Assert.Contains("<code>./rows.md:inplace</code>", await ShownWithoutPlacesAsync("`./rows.md:inplace`"));
        Assert.Contains("<a href=\"x.md\">see ./rows.md now</a>", await ShownWithoutPlacesAsync("[see ./rows.md:inplace now](x.md)"));
    }

    [Fact]
    public async Task The_values_of_a_field_are_put_in_without_its_name()
    {
        _ = Tree.File("docs/john.md", "phone:: *123*\npet:: rex\nstatus::\npet:: tom\nabout::\n\none\n\ntwo\n::\nabout:: three\nself:: <./john.md#self:inplace>");

        Assert.Contains("<p>Call <em>123</em>.</p>", await ShownWithoutPlacesAsync("Call <./john.md#phone:inplace>."));
        Assert.Contains("<p>rex<br />\ntom</p>", await ShownWithoutPlacesAsync("./john.md#pet:inplace"));
        Assert.Matches("<p>one</p>\\s*(<!--block-->)?<p>two</p>\\s*(<!--block-->)?<p>three</p>", await ShownWithoutPlacesAsync("./john.md#about:inplace"));
        Assert.Contains("<p>()</p>", await ShownWithoutPlacesAsync("(<./john.md#status:inplace>)"));
        Assert.Contains("<dd>123</dd>", (await ShownWithoutPlacesAsync("call:: <./john.md#phone:inplace>")).Replace("<em>", "").Replace("</em>", ""));
        // It would never end
        Assert.Contains("john.md#self", await ShownWithoutPlacesAsync("./john.md#self:inplace"));
    }

    [Fact]
    public async Task What_it_leads_to_stays_that_of_its_own_directory()
    {
        _ = Tree.File("team/deep/part.md", "[a](b.md) [c](../c.md#d) [e](/e.md) [f](#f) [g](https://example.com/) [h](?edit) ![i](i.png) [j][r] ./more.md ../plan.md\n\n[r]: ./r.md");
        _ = Tree.File("team/deep/more.md", "more");

        string shown = await ShownWithoutPlacesAsync("../team/deep/part.md:inplace\n\n[own](b.md) ./a.md");

        Assert.Contains(Link("/team/deep/b.md", "a"), shown);
        Assert.Contains(Link("/team/deep/../c.md#d", "c"), shown);
        Assert.Contains(Link("/e.md", "e"), shown);
        Assert.Contains(Link("#user-content-f", "f"), shown);
        Assert.Contains("<a href=\"https://example.com/\" target=\"_blank\"", shown);
        Assert.Contains(Link("/team/deep/part.md?edit", "h"), shown);
        Assert.Contains("src=\"/team/deep/i.png?raw\"", shown);
        Assert.Contains(Link("/team/deep/./r.md", "j"), shown);
        Assert.Contains("<a href=\"/team/deep/more.md\" class=\"reference\">./more.md</a>", shown);
        Assert.Contains("<a href=\"/team/plan.md\" class=\"reference\">../plan.md</a>", shown);
        Assert.Contains(Link("b.md", "own"), shown);
        Assert.Contains("<a href=\"/docs/a.md\" class=\"reference\">./a.md</a>", shown);
    }

    [Fact]
    public async Task Media_is_shown_and_anything_else_is_a_link()
    {
        _ = Tree.File("docs/my [pic] (1).png", "x");
        _ = Tree.File("docs/clip.mp4", "x");
        _ = Tree.File("docs/code.cs", "x");

        Assert.Contains("<img src=\"/docs/my%20%5Bpic%5D%20%281%29.png?raw\" alt=\"my [pic] (1).png\"", await ShownAsync("<./my%20%5Bpic%5D%20(1).png:inplace>"));
        Assert.Contains("<video controls", await ShownAsync("./clip.mp4:inplace"));
        Assert.Contains(Link("/docs/code.cs", "./code.cs"), await ShownAsync("./code.cs:inplace"));
        Assert.Contains(LinkWithCard("/docs/nested", "./nested"), await ShownAsync("./nested:inplace"));
    }

    [Fact]
    public async Task Of_a_section_only_what_is_in_it_is_put_in()
    {
        _ = Tree.File("docs/shop.md", "# Shop\n\nintro\n\n## Rake {#rake}\n\n12 €\n\n### Used\n\n7 €\n\n## Spade\n\n10 € [map](m.md)\n");

        Assert.Contains("<p>It costs 10 € <a href=\"m.md\">map</a>.</p>", (await ShownWithoutPlacesAsync("It costs <./shop.md#spade:inplace>.")).Replace("/docs/m.md", "m.md"));
        string rake = await ShownAsync("./shop.md#rake:inplace");
        Assert.Matches("<p data-inplace-file=\"/docs/shop.md\" data-inplace-line=\"7\" data-inplace-column=\"1\">12 €</p>\\s*(<!--block-->)?<h3[^>]*>Used</h3>", rake);
        Assert.DoesNotContain("10 €", rake);
        Assert.DoesNotContain("Rake", rake);
        Assert.DoesNotContain("intro", rake);
        // (As the id is in the page)
        Assert.Contains("12 €", await ShownAsync("./shop.md#user-content-rake:inplace"));
        // All of it, without an end of its own
        Assert.Contains("intro", await ShownAsync("./shop.md#shop:inplace"));
    }

    [Fact]
    public async Task A_section_that_is_not_there_is_red_in_place_and_a_link_otherwise()
    {
        _ = Tree.File("docs/shop.md", "# Shop");

        string shown = await ShownAsync("./shop.md#rake:inplace ./shop.md#rake:link ./shop.md#shop:inplace");

        Assert.Contains("<span class=\"reference-not-found\">./shop.md#rake:inplace</span> " + LinkWithCard("/docs/shop.md#rake", "./shop.md#rake"), shown);
        // (An empty one is there)
        Assert.DoesNotContain("#shop", shown);
    }

    [Fact]
    public async Task A_file_can_put_in_another_section_of_its_own_but_not_the_one_the_reference_is_in()
    {
        string shown = await ShownAsync("costs ./page.md#price:inplace\n\n# Price\n\n12 €\n\n# Loop\n\nin ./page.md#loop:inplace");

        Assert.Contains("costs 12 €", shown);
        Assert.Contains("in " + LinkWithCard("/docs/page.md#loop", "./page.md#loop"), shown);

        // Through another file
        _ = Tree.File("docs/other.md", "other ./page.md#loop:inplace");
        Assert.Contains("in other " + LinkWithCard("/docs/page.md#loop", "./page.md#loop"), await ShownAsync("# Loop\n\nin ./other.md:inplace"));
    }

    [Fact]
    public async Task What_puts_in_itself_ends_with_a_link()
    {
        Assert.Contains("me " + LinkWithCard("/docs/page.md", "./page.md"), await ShownAsync("me ./page.md:inplace"));

        _ = Tree.File("docs/one.md", "one ./two.md:inplace");
        _ = Tree.File("docs/two.md", "two ./one.md:inplace");
        Assert.Contains("one two " + LinkWithCard("/docs/one.md", "./one.md"), await ShownAsync("./one.md:inplace"));
        // (Twice after each other is fine)
        _ = Tree.File("docs/two.md", "two");
        Assert.Contains("one two one two", await ShownAsync("./one.md:inplace ./one.md:inplace"));
    }

    [Fact]
    public async Task Only_so_many_are_put_inside_each_other_and_in_one_file()
    {
        for (int i = 1; i <= 7; i++)
            _ = Tree.File($"docs/level{i}.md", $"in{i} ./level{i + 1}.md:inplace");
        Assert.Contains("in1 in2 in3 in4 in5 " + LinkWithCard("/docs/level6.md", "./level6.md"), await ShownAsync("./level1.md:inplace"));

        // Each puts in ten of the next, which would be a million
        for (int i = 1; i <= 4; i++)
            _ = Tree.File($"docs/many{i}.md", string.Concat(Enumerable.Repeat($"./many{i + 1}.md:inplace\n", 10)));
        _ = Tree.File("docs/many5.md", "lots");
        string many = await ShownAsync(string.Concat(Enumerable.Repeat("./many1.md:inplace\n", 10)));
        Assert.InRange(many.Split("lots").Length - 1, 1, InplaceFiles.MostFiles);
        Assert.Contains("<a href=\"/docs/many", many);
    }

    [Fact]
    public async Task What_would_make_it_too_large_is_a_link()
    {
        _ = Tree.File("docs/large.md", "large " + new string('x', 1_500_000));

        string shown = await ShownAsync("./large.md:inplace\n\n./large.md:inplace");

        Assert.Single(Regex.Matches(shown, "large x"));
        Assert.Contains(LinkWithCard("/docs/large.md", "./large.md"), shown);
    }

    [Fact]
    public async Task Each_reader_gets_what_they_may_open_also_inside_of_others()
    {
        _ = Tree.File("docs/part.md", "part ./../vault/secret.md:inplace /vault/missing.md:inplace");
        _ = Tree.File("vault/secret.md", "the secret");

        string alices = await ShownAsync("/vault/secret.md:inplace ./part.md:inplace");
        Assert.DoesNotContain("the secret", alices);
        Assert.Contains("<span class=\"reference-not-found\">/vault/secret.md:inplace</span> part "
            + "<span class=\"reference-not-found\">./../vault/secret.md:inplace</span> "
            + "<span class=\"reference-not-found\">/vault/missing.md:inplace</span>", alices);

        Assert.Contains("the secret part the secret <span", await ShownAsync(user: Users.Carol));
        // (Also right after Carol, whose rendering isn't Alice's)
        Assert.Equal(alices, await ShownAsync());
        Assert.DoesNotContain("the secret", await ShownAsync(user: Users.Anonymous));
    }

    [Fact]
    public async Task What_a_password_locks_is_put_in_only_with_it()
    {
        string locked = await ShownAsync("/safe/inside.md:inplace");
        Assert.DoesNotContain("secret text", locked);
        Assert.Contains(Link("/safe/inside.md", "/safe/inside.md"), locked);

        string body = await BodyOf(await WithPasswordAsync(Users.Alice, HttpMethod.Get, "/" + Page, SafePassword));
        Assert.Contains("secret text", body);
    }

    [Fact]
    public async Task Html_and_addresses_in_it_are_as_harmless_as_in_the_file_itself()
    {
        _ = Tree.File("docs/evil.md", "<script>alert(1)</script> [a](javascript:alert(1)) [b](\\\\evil.example/x) ![c](javascript:alert(1))");

        string shown = await ShownAsync("./evil.md:inplace <./evil.md:inplace>");

        Assert.DoesNotContain("<script", shown);
        Assert.DoesNotContain("javascript:", shown);
    }

    [Fact]
    public async Task Each_part_says_where_it_is_written()
    {
        _ = Tree.File("docs/nested/part.md", "\r\n\r\n# Part\r\n\r\ninner\r\n\r\n```\r\ncode\r\n```\r\n");

        string shown = await ShownAsync("first\n\n./nested/part.md:inplace\n\nlast\n\n- item");

        Assert.Matches("<p data-source-line=\"1\" data-source-column=\"1\">first", shown);
        Assert.Matches("<h1[^>]* data-inplace-file=\"/docs/nested/part.md\" data-inplace-line=\"3\" data-inplace-column=\"1\">Part", shown);
        Assert.Matches("<p data-inplace-file=\"/docs/nested/part.md\" data-inplace-line=\"5\" data-inplace-column=\"1\">inner", shown);
        Assert.Matches("<div data-inplace-file=\"/docs/nested/part.md\" data-inplace-line=\"7\"", shown);
        Assert.Matches("<p data-source-line=\"5\" data-source-column=\"1\">last", shown);
        Assert.Matches("<li data-source-line=\"7\"", shown);
    }

    [Fact]
    public async Task An_empty_file_leaves_nothing()
    {
        _ = Tree.File("docs/empty.md", "\n\n");

        Assert.Contains("<p>a  b</p>", await ShownWithoutPlacesAsync("a ./empty.md:inplace b"));
        Assert.DoesNotContain("empty.md", await ShownAsync("./empty.md:inplace"));
    }

    [Fact]
    public async Task A_page_that_connects_again_gets_all_anew_if_what_is_put_in_changed()
    {
        _ = Tree.File("docs/part.md", "before");
        _ = Tree.File(Page, "./part.md:inplace\n\nown");
        await using LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, [LivePreviews.MessageName], Cancellation, entryPath: Page);
        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/" + Page));
        uint version = uint.Parse(Regex.Match(body, "id=\"markdown-preview\"[^>]* data-version=\"(\\d+)\"").Groups[1].Value);
        JsonElement same = await page.InvokeAsync("WatchPreview", [version], Cancellation);
        Assert.False(same.TryGetProperty("blocks", out _));

        _ = Tree.File("docs/part.md", "one\n\ntwo");
        JsonElement changed = await page.InvokeAsync("WatchPreview", [version], Cancellation);

        Assert.Equal(3, changed.GetProperty("blocks").GetArrayLength());
    }
}
