using System.Net;
using System.Text.RegularExpressions;
using Notes.Features.Markdown.References.InEditor;

namespace Notes.Tests.Integration.Markdown;

/// <summary>References to the file they are written in (docs/usage/references.md, Of the file itself): its own keyword, <c>#phone</c>, <c>$title</c>.</summary>
public sealed class OwnReferenceTests(NotesAppFactory app) : IntegrationTest(app)
{
    private const string Fields = "phone:: +43 *660*\n\n## Way there\n\n";

    private static string PreviewOf(string body)
    {
        string preview = Regex.Match(body, "<article id=\"markdown-preview\"[^>]*>(.*?)</article>", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Replace(preview, " data-(source|inplace)-[a-z]+=\"[^\"]*\"|<!--block-->", "");
    }

    /// <summary>What the last paragraph of docs/me.md shows, which has the text after a title, a field and a heading.</summary>
    private async Task<string> ShownAsync(string text, string query = "")
    {
        _ = Tree.File("docs/me.md", "# My *Title*\n\n" + Fields + text);
        return LastParagraph(await PageAsync("docs/me.md", query));
    }

    private async Task<string> PageAsync(string file, string query = "")
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Alice, $"/{file}{query}");
        await AssertStatus(HttpStatusCode.OK, response);
        return PreviewOf(await BodyOf(response));
    }

    private static string LastParagraph(string preview) => Regex.Matches(preview, "<p>(.*?)</p>", RegexOptions.Singleline)[^1].Groups[1].Value;

    [Theory]
    [InlineData("@me")]
    [InlineData("@me#phone")]
    [InlineData("@me$title")]
    [InlineData("@me:inplace")]
    [InlineData("[x](@me)")]
    public async Task Its_own_keyword_is_ordinary_text(string written)
    {
        Tree.Keywords("docs", Cfg.Keywords("", ("me.md", """{ "name": "@me" }"""), ("a.md", """{ "name": "@a" }""")));

        string shown = await ShownAsync($"it is {written} here");

        Assert.DoesNotContain("reference", shown);
        if (!written.Contains('['))
            Assert.Equal($"it is {written} here", shown);
        // Another file finds it, and so does this one the others
        _ = Tree.File("docs/other.md", "it is @me here");
        Assert.Contains("href=\"/docs/me.md\"", await PageAsync("docs/other.md"));
        Assert.Contains("href=\"/docs/a.md\"", await ShownAsync("@a"));
        Assert.Contains("href=\"/docs/me.md#phone\"", await ShownAsync("./me.md#phone"));
    }

    [Fact]
    public async Task Another_entry_with_the_same_keyword_is_meant()
    {
        Tree.Keywords("docs", Cfg.Keywords("", ("me.md", """{ "name": "@both" }"""), ("a.md", """{ "name": "@both" }""")));

        Assert.Contains("href=\"/docs/a.md\"", await ShownAsync("@both"));
        _ = Tree.File("docs/other.md", "@both");
        Assert.Contains("reference-not-found", await PageAsync("docs/other.md"));
    }

    [Fact]
    public async Task In_another_file_it_stays_text_in_what_is_put_in_place()
    {
        Tree.Keywords("docs", Cfg.Keywords("", ("me.md", """{ "name": "@me" }""")));
        _ = Tree.File("docs/me.md", "# Inner\n\nphone:: 12\n\nI am @me, $title, #phone");
        _ = Tree.File("docs/outer.md", "# Outer\n\nphone:: 34\n\n@me:inplace\n\nand $title #phone");

        string shown = await PageAsync("docs/outer.md");

        Assert.Contains("I am @me, Inner, <a href=\"/docs/me.md#phone\" class=\"reference\">12</a>", shown);
        Assert.Contains("and Outer <a href=\"/docs/outer.md#phone\" class=\"reference\">34</a>", shown);
    }

    [Theory]
    [InlineData("$title was here", "My Title was here")]
    [InlineData("($fileName)", "($fileName)")]
    [InlineData("(<$fileName>)", "(me.md)")]
    [InlineData("$path $directory $name", "/docs/me.md /docs me")]
    [InlineData("$title:link", "<a href=\"/docs/me.md\" data-card=\"true\">My Title</a>")]
    [InlineData("#phone", "<a href=\"/docs/me.md#phone\" class=\"reference\">+43 660</a>")]
    [InlineData("#phone:link", "<a href=\"/docs/me.md#phone\" data-card=\"true\">+43 660</a>")]
    [InlineData("#phone:inplace", "+43 <em>660</em>")]
    [InlineData("#way-there", "<a href=\"/docs/me.md#way-there\" class=\"reference\">#way-there</a>")]
    [InlineData("#todo $5 $other ##phone x#phone \\#phone", "#todo $5 $other ##phone x#phone #phone")]
    [InlineData("#todo:inplace", "#todo:inplace")]
    [InlineData("`#phone $title`", "<code>#phone $title</code>")]
    public async Task What_it_has_is_shown_and_anything_else_is_text(string written, string shown)
        => Assert.Equal(shown, await ShownAsync(written));

    [Fact]
    public async Task A_name_after_a_dollar_wins_over_math_that_starts_with_it()
    {
        Assert.Equal("me = 3$", await ShownAsync("$name = 3$"));
        Assert.Contains("math", await ShownAsync("${name} = 3$"));
        Assert.Contains("math", await ShownAsync("$x$"));
    }

    [Fact]
    public async Task A_link_within_the_page_stays_one()
    {
        string shown = await ShownAsync("[call](#phone) [me](#phone:default)");

        Assert.DoesNotContain("reference", shown.Split("</a>")[0]);
        Assert.Contains("<a href=\"/docs/me.md#phone\" class=\"reference\">me</a>", shown);
    }

    [Fact]
    public async Task While_it_is_edited_the_values_are_those_of_the_text_there()
    {
        _ = Tree.File("docs/me.md", "# Old\n\nphone:: 1");

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/me.md?render", "# New\n\nphone:: 2\n\n$title #phone");

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Matches("New <a href=\"/docs/me.md#phone\"[^>]*>2</a>", await BodyOf(response));
    }

    [Fact]
    public async Task The_editor_colors_only_what_is_there()
    {
        _ = Tree.File("docs/me.md", "x");
        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/me.md?references", "phone:: 1\n\n#phone #todo $title $5");

        await AssertStatus(HttpStatusCode.OK, response);
        ColoredReference[] colored = (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<ColoredReference[]>(response.Content, TestContext.Current.CancellationToken))!;
        Assert.Equal(2, colored.Length);
    }

    [Fact]
    public async Task Many_words_with_a_hash_leave_room_for_the_references()
    {
        Tree.Keywords("docs", Cfg.Keywords("", ("a.md", """{ "name": "@a" }""")));
        string words = string.Join(' ', Enumerable.Range(0, 3000).Select(i => "#w" + i));

        Assert.EndsWith("<a href=\"/docs/a.md\" class=\"reference\">@a</a>", await ShownAsync(words + " @a"));
    }
}
