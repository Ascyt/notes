using Notes.Features.Markdown;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Markdown;

/// <summary>How references to a path are written in a markdown file, and how they are shown (docs/usage/references.md).</summary>
public sealed class PathReferenceTests
{
    /// <summary>Every path leads to an entry that has a card, but for those with "missing" in them.</summary>
    private static string Render(string markdown)
        => MarkdownRenderer.Render(markdown, "notes.example", references: PathsIn(markdown).Distinct()
            .ToDictionary(path => new WrittenReference("", path), path => path.Contains("missing") ? null : new ReferenceTarget("/to" + path.TrimStart('.'), "shown.md") { HasCard = true })).Html;

    private static IEnumerable<string> PathsIn(string markdown)
        => MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5)).References.Select(found => found.Reference.Text);

    private static string Card(string path) => $"<a href=\"/to{path.TrimStart('.')}\" class=\"reference\">{path}</a>";

    private static string Red(string written) => $"<span class=\"reference-not-found\">{written}</span>";

    [Theory]
    [InlineData("./a.md")]
    [InlineData("../a.md")]
    [InlineData("../../a.md")]
    [InlineData("/docs/a.md")]
    [InlineData("./a%20b.md#part")]
    [InlineData("./ü.md")]
    public void A_path_that_stands_on_its_own_is_a_reference(string path)
    {
        string html = Render($"{path} and {path}\n{path}");

        Assert.Equal(3, html.Split("class=\"reference\"").Length - 1);
        Assert.Contains($">{path}</a>", html);
    }

    [Theory]
    [InlineData("and/or")]
    [InlineData("x./a.md")]
    [InlineData("(./a.md)")]
    [InlineData("/ and // and //host/a")]
    [InlineData("https://example.com/a.md")]
    [InlineData("`./a.md`")]
    [InlineData("```\n./a.md\n```")]
    [InlineData("    ./a.md")]
    [InlineData("$ ./a.md $")]
    [InlineData("\\./a.md")]
    [InlineData("\\</docs/a.md>")]
    [InlineData("[text](./a.md)")]
    [InlineData("![image](./a.png)")]
    [InlineData("< and >")]
    public void Anything_else_is_not(string markdown)
        => Assert.Empty(PathsIn(markdown));

    [Fact]
    public void Two_backslashes_are_one_and_a_reference()
        => Assert.Contains("\\" + Card("./a.md"), Render("x \\\\./a.md"));

    [Theory]
    [InlineData("It costs <./a.md>.", "It costs {0}.")]
    [InlineData("(<./a.md>)", "({0})")]
    [InlineData("text < ./a.md> other", "text {0} other")]
    public void Angle_brackets_and_the_space_in_them_are_left_out(string markdown, string expected)
        => Assert.Contains(string.Format(expected, Card("./a.md")), Render(markdown));

    [Fact]
    public void What_means_something_in_markdown_keeps_its_meaning_next_to_a_path()
    {
        Assert.Contains("<strong>see ./a.md</strong>", Render("**see ./a.md**"));
        string table = Render("| a | b |\n|---|---|\n| ./a.md | x |");
        Assert.Contains(Card("./a.md") + "</td>", table);
        Assert.Contains(Card("./a.md"), Render("> ./a.md"));
        Assert.Contains(Card("./a.md"), Render("- [ ] ./a.md"));
    }

    [Fact]
    public void A_type_is_not_shown_and_chooses_how_it_is()
    {
        Assert.Contains(Card("./a.md"), Render("./a.md:default"));
        Assert.Contains("<a href=\"/to/a.md\" data-card=\"true\">./a.md</a>", Render("./a.md:link"));
        // Not a type: a part of the name
        Assert.Contains(Card("./a.md:other"), Render("./a.md:other"));
    }

    [Fact]
    public void A_link_to_a_path_is_a_reference_only_with_a_type()
    {
        Assert.Contains("<a href=\"./a.md\">some <em>text</em></a>", Render("[some *text*](./a.md)"));
        Assert.Contains("<a href=\"/to/a.md\" class=\"reference\">some <em>text</em></a>", Render("[some *text*](./a.md:default)"));
        Assert.Contains("<a href=\"/to/a.md\" title=\"T\" data-card=\"true\">text</a>", Render("[text](./a.md:link \"T\")"));
        Assert.Contains(Red("text"), Render("[text](./missing.md:link)"));
    }

    [Fact]
    public void A_path_that_leads_nowhere_is_shown_as_it_is_written()
    {
        Assert.Contains(Red("./missing.md:inplace"), Render("./missing.md:inplace"));
        Assert.Contains("x" + Red("&lt; ./missing.md&gt;"), Render("x< ./missing.md>"));
    }

    [Fact]
    public void The_end_of_an_html_element_stays_text()
        => Assert.Contains("&lt;b&gt;x&lt;/b&gt;", MarkdownRenderer.Render("<b>x</b>", "notes.example",
            references: new Dictionary<WrittenReference, ReferenceTarget?> { [new("", "/b")] = null }).Html);

    [Fact]
    public void A_reference_that_was_not_looked_up_is_text()
        => Assert.Contains(">./a.md &lt;./b.md&gt;</p>", MarkdownRenderer.Render("./a.md <./b.md>", "notes.example").Html);

    [Fact]
    public void There_is_no_link_in_a_link_or_in_the_description_of_an_image()
    {
        Assert.Contains("<a href=\"x.md\">see ./a.md now</a>", Render("[see ./a.md now](x.md)"));
        Assert.Contains("alt=\"see ./a.md now\"", Render("![see ./a.md now](x.png)"));
    }

    [Fact]
    public void Nothing_in_an_address_can_leave_its_attribute()
    {
        string html = MarkdownRenderer.Render("./a", "notes.example",
            references: new Dictionary<WrittenReference, ReferenceTarget?> { [new("", "./a")] = new("/\"onclick=\"x") }).Html;

        Assert.DoesNotContain("\"onclick", html);
    }

    [Theory]
    [InlineData("./c.md", "a/b", "a/b/c.md")]
    [InlineData("../c.md", "a/b", "a/c.md")]
    [InlineData("/c.md", "a/b", "c.md")]
    [InlineData("./x/../c%20d.md", "", "c d.md")]
    [InlineData("./", "a", "a")]
    [InlineData("../c.md", "", null)]
    [InlineData("/a/../../c.md", "x", null)]
    [InlineData("./%2e%2e/c.md", "a/b", null)]
    [InlineData("./a%2Fb", "", null)]
    [InlineData("./a%5Cb", "", null)]
    public void Paths_lead_from_the_directory_of_the_file_and_never_out_of_the_root(string path, string directory, string? expected)
        => Assert.Equal(expected, EntryReference.NamesOf(path, directory) is { } names ? string.Join('/', names) : null);

    [Theory]
    [InlineData("- a ./b")]
    [InlineData("</a>")]
    [InlineData(">./a")]
    [InlineData("[a](x/y:link)")]
    [InlineData("\\\\/a")]
    public void The_quick_look_misses_no_text_with_references(string markdown) => Assert.True(EntryReference.MayPathsBeIn(markdown));

    [Fact]
    public void The_quick_look_leaves_out_ordinary_texts()
        => Assert.False(EntryReference.MayPathsBeIn("and/or, [a](./b.md), [c](../d.md#e), ![f](/g.png), https://example.com/h and h:i"));

    [Theory]
    [InlineData("see ./a.md, then", "./a.md", ",")]
    [InlineData("see ./a.md.", "./a.md", ".")]
    [InlineData("see ./a.md...", "./a.md", "...")]
    [InlineData("see ./a.md:", "./a.md", ":")]
    [InlineData("(see ./a.md).", "./a.md", ").")]
    [InlineData("see ./a(1).md!", "./a(1).md", "!")]
    [InlineData("see ./a_(1);", "./a_(1)", ";")]
    [InlineData("see ../..", "../..", "")]
    [InlineData("see ../.., then", "../..", ",")]
    public void Punctuation_at_the_end_is_not_a_part_of_it(string markdown, string path, string after)
        => Assert.Contains($">{path}</a>{after}", Render(markdown));

    [Fact]
    public void Punctuation_after_the_type_is_not_a_part_of_it_either()
        => Assert.Contains("<a href=\"/to/a.md\" data-card=\"true\">./a.md</a>, then", Render("see ./a.md:link, then"));

    [Fact]
    public void A_question_mark_and_what_is_in_brackets_stay_a_part_of_it()
    {
        Assert.Equal(["./a.md?"], PathsIn("is it ./a.md?"));
        Assert.Equal(["./a.md."], PathsIn("<./a.md.>"));
    }

    [Theory]
    [InlineData("a ./b.md:inplace, c", "./b.md:inplace")]
    [InlineData("> one\r\n> two ./b.md:inplace\r\n> three", "./b.md:inplace")]
    [InlineData("- one\n  two < ./b.md:inplace >x", "< ./b.md:inplace >")]
    [InlineData("| a |\n|---|\n| ./b.md:inplace |", "./b.md:inplace")]
    [InlineData("1.\t*a*\n\n\t`x` ./b.md:inplace", "./b.md:inplace")]
    [InlineData("a [text *x*](./b.md:inplace \"T\") b", "[text *x*](./b.md:inplace \"T\")")]
    [InlineData("a [text][r] b\n\n[r]: ./b.md:inplace", "[text][r]")]
    [InlineData("a \\\\./b.md:inplace", "./b.md:inplace")]
    public void It_is_known_where_a_reference_is_in_the_text(string markdown, string written)
    {
        FoundReference found = Assert.Single(MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5)).References);

        Assert.True(found.CanBeReplaced);
        Assert.Equal(written, markdown[found.Start..found.End]);
    }

    [Fact]
    public void Nothing_can_be_put_in_a_link_or_the_description_of_an_image()
        => Assert.All(MarkdownRenderer.ReferencesIn("[a ./b.md:inplace c](d) ![a ./b.md:inplace c](d)", TimeSpan.FromSeconds(5)).References,
            found => Assert.False(found.CanBeReplaced));
}
