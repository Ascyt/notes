using System.Diagnostics;
using System.Text.RegularExpressions;
using Notes.Features.Markdown;
using Notes.Features.Markdown.Rendering;

namespace Notes.Tests.Unit.Markdown;

/// <summary>The sections of a markdown file: their names, and what is in them (docs/usage/viewing-and-editing.md, Sections).</summary>
[Collection(nameof(TimedTests))]
public sealed class MarkdownSectionsTests
{
    private static string SectionOf(string markdown, string name)
    {
        SectionExtent extent = Assert.Single(MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5)).Sections[name]);
        return markdown[extent.Start..extent.End];
    }

    private static IEnumerable<string> IdsIn(string html) => Regex.Matches(html, "<h\\d id=\"user-content-([^\"]*)\"").Select(match => match.Groups[1].Value);

    [Theory]
    [InlineData("# A\none\n## B\ntwo\n# C\nthree", "a", "one\n## B\ntwo\n")]
    [InlineData("# A\none\n## B\ntwo\n# C\nthree", "b", "two\n")]
    [InlineData("# A\none\n## B\ntwo\n# C\nthree", "c", "three")]
    [InlineData("### Deep\none\n# High\ntwo", "deep", "one\n")]
    [InlineData("## Title {#own}\r\n\r\none\r\n## Next", "own", "\r\none\r\n")]
    [InlineData("Title {#own}\n---\none", "own", "one")]
    [InlineData("two\nlines\n===\none", "two-lines", "one")]
    [InlineData("# A", "a", "")]
    [InlineData("# A\n# B", "a", "")]
    [InlineData("# A ##   \none", "a", "one")]
    [InlineData("> # A\n> one\n>\n> # B\n> two\n\nafter", "a", "> one\n>\n")]
    [InlineData("> # A\n> one\n>\n> # B\n> two\n\nafter", "b", "> two")]
    [InlineData("# A\n```\n# no heading\n```\n# B", "a", "```\n# no heading\n```\n")]
    public void A_section_goes_up_to_the_next_heading_of_its_level_or_a_higher_one(string markdown, string name, string expected)
        => Assert.Equal(expected, SectionOf(markdown, name));

    [Fact]
    public void Every_heading_has_a_name_of_its_own()
    {
        Assert.Equal(["my-title", "own", "my-title-1", "own-1", "section"],
            IdsIn(MarkdownRenderer.Render("# My title\n# X {#own}\n# My title\n# Y {#own}\n# ![](a.png)", "notes.example").Html));
        // The first one with the name keeps it
        Assert.Equal("one\n", SectionOf("# X {#own}\none\n# Own\ntwo", "own"));
        Assert.Equal("two", SectionOf("# X {#own}\none\n# Own\ntwo", "own-1"));
    }

    [Fact]
    public void Many_of_the_same_name_take_no_time()
    {
        string markdown = string.Concat(Enumerable.Repeat("# a {#own}\n\n", 20_000));
        Stopwatch watch = Stopwatch.StartNew();

        Assert.Equal(20_000, MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(30)).Sections.Count);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
    }
}
