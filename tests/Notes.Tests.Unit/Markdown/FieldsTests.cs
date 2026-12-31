using System.Diagnostics;
using System.Text.RegularExpressions;
using Notes.Features.Markdown;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;

namespace Notes.Tests.Unit.Markdown;

/// <summary>Values with a name in a markdown file (docs/usage/fields.md).</summary>
[Collection(nameof(TimedTests))]
public sealed class FieldsTests
{
    private static RenderedMarkdown Render(string markdown) => MarkdownRenderer.Render(markdown, "notes.example");

    private static string Html(string markdown) => Regex.Replace(Render(markdown).Html, " data-source-[a-z]+=\"\\d+\"", "");

    /// <summary>The names and values as they are shown: "name=value|value".</summary>
    private static IEnumerable<string> ShownIn(string markdown)
        => Regex.Matches(Html(markdown), "<dt[^>]*>(.*?)</dt>((?:\\s*<dd[^>]*>.*?</dd>)+)", RegexOptions.Singleline).Select(field => field.Groups[1].Value + "="
            + string.Join('|', Regex.Matches(field.Groups[2].Value, "<dd[^>]*>(.*?)</dd>", RegexOptions.Singleline).Select(value => value.Groups[1].Value.Trim())));

    private static string Translate(string markdown)
        => MarkdownRenderer.Translate(new MarkdownSource(markdown), new FullAddresses(new Uri("https://notes.example/page.md"), "raw"), TimeSpan.FromSeconds(30), 1_000_000)!;

    [Theory]
    [InlineData("born:: 1990-04-12", "born=1990-04-12")]
    [InlineData("text\nborn:: *1990*  \nmore", "born=<em>1990</em>")]
    [InlineData("a:: 1\r\nb:: 2\r\n", "a=1", "b=2")]
    [InlineData("Größe-2_x:: 1. April", "Größe-2_x=1. April")]
    [InlineData("a:: - x :: y", "a=- x :: y")]
    [InlineData("- item\na:: 1", "a=1")]
    [InlineData("> quote\na:: 1", "a=1")]
    [InlineData("a | b\n--|--\n1 | 2\na:: 1", "a=1")]
    [InlineData("- item\n  ```\n  code\na:: 1", "a=1")]
    [InlineData("[^1]: note\na:: 1[^1]", "a=1")]
    [InlineData("term\n: meaning\n\na:: 1", "term=meaning", "a=1")]
    [InlineData("```\ncode\n```\na:: 1", "a=1")]
    [InlineData(":::note\n```\n:::\na:: 1", "a=1")]
    [InlineData("^^^\n^^^\na:: 1", "a=1")]
    [InlineData("^^ footer\na:: 1", "a=1")]
    public void A_field_is_a_line_with_a_name_and_a_value(string markdown, params string[] fields)
    {
        string[] shown = [.. ShownIn(markdown).Select(field => Regex.Replace(field, "<a .*</a>", ""))];

        Assert.Equal(fields, shown);
    }

    [Theory]
    [InlineData("born::1990")]
    [InlineData("std::vector")]
    [InlineData("two words:: 1")]
    [InlineData("1a:: 1")]
    [InlineData(" a:: 1")]
    [InlineData("    a:: 1")]
    [InlineData("> a:: 1")]
    [InlineData("- a:: 1")]
    [InlineData("- x\n  a:: 1")]
    [InlineData(":::note\na:: 1\n:::")]
    [InlineData("```\na:: 1\n```")]
    [InlineData("~~~~\n~~~\na:: 1\n~~~~")]
    [InlineData("$$\na:: 1\n$$")]
    [InlineData("^^^\na:: 1\n^^^")]
    [InlineData("::\ntext\n::")]
    public void Anything_else_is_ordinary_text(string markdown) => Assert.DoesNotContain("markdown-fields", Html(markdown));

    [Fact]
    public void A_name_has_at_most_64_characters()
    {
        Assert.Contains("markdown-fields", Html(new string('a', 64) + ":: 1"));
        Assert.DoesNotContain("markdown-fields", Html(new string('a', 65) + ":: 1"));
    }

    [Fact]
    public void A_backslash_makes_it_ordinary_text()
    {
        Assert.Equal("<p>born:: 1990<br />\nmore *</p>\n", Html("\\born:: 1990\nmore \\*"));
        Assert.Equal("born:: 1990", Translate("\\born:: 1990"));
        // Where no field could be, it is left out as before any other word
        Assert.Contains(">born::1990", Html("\\born::1990"));
        Assert.Contains(">born:: 1990", Html("> \\born:: 1990"));
    }

    [Fact]
    public void A_longer_value_may_have_anything_in_it()
    {
        string html = Html("about::\nOne\n\n- a\n\n```\n::\nb:: 1\n```\n::\nafter");

        Assert.Matches("(?s)<dt[^>]*>about</dt>\\s*<dd[^>]*>\\s*<p>One</p>\\s*<ul>.*</ul>.*::\\s+b:: 1.*</dd>\\s*</dl>\\s*<p>after</p>", html);
    }

    [Theory]
    [InlineData("a::\ntext\n\nb:: 1\n::", "<p>text</p>\n", "b=1")]
    [InlineData("a::\ntext", "<p>text</p>\n")]
    [InlineData("a::\nb::\ntext\n::", "", "b=<p>text</p>")]
    [InlineData("a:: 1\ntext\n::", "<p>text<br />\n::</p>\n", "a=1")]
    public void A_longer_value_that_is_not_closed_takes_nothing_in(string markdown, string text, params string[] fields)
    {
        Assert.Equal(fields, ShownIn(markdown));
        Assert.Contains(text, Html(markdown));
    }

    [Fact]
    public void What_follows_an_empty_field_can_still_have_footnotes()
        => Assert.Contains("class=\"footnotes\"", Html("status::\n\ntext[^1]\n\n[^1]: note"));

    [Theory]
    [InlineData("a::")]
    [InlineData("a::  \t")]
    [InlineData("a::\n::")]
    [InlineData("a::\n\n\n::\n")]
    public void An_empty_field_is_not_shown(string markdown)
    {
        Assert.Equal("", Html(markdown));
        Assert.Empty(MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5)).Sections["a"]);
    }

    [Fact]
    public void Values_of_one_name_are_together_as_long_as_the_fields_follow_each_other()
    {
        Assert.Equal(["Pet=rex|tom", "b=1"], ShownIn("Pet:: rex\nb:: 1\npet:: tom"));
        Assert.Equal(["pet=rex", "pet=tom"], ShownIn("pet:: rex\n\npet:: tom"));
    }

    [Fact]
    public void Nothing_in_a_field_can_run_a_script()
    {
        string html = Html("a:: <script>alert(1)</script> [x](javascript:alert(1)) {#own onclick=alert(1)}\nb::\n<img src=x onerror=alert(1)>\n::");

        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("href=\"javascript", html);
        Assert.DoesNotContain("onclick=\"", html);
    }

    [Fact]
    public void Each_value_says_where_it_is_written()
    {
        string html = Render("text\n\nphone:: 123\nabout::\nlonger\n::").Html;

        Assert.Matches("<dt id=\"user-content-phone\" data-source-line=\"3\" data-source-column=\"1\">phone</dt>\\s*<dd data-source-line=\"3\" data-source-column=\"9\">123</dd>", html);
        Assert.Contains("<p data-source-line=\"5\" data-source-column=\"1\">longer</p>", html);
    }

    [Fact]
    public void After_the_most_fields_comes_ordinary_text()
        => Assert.Equal(1000, ShownIn(string.Concat(Enumerable.Range(0, 1005).Select(i => $"a{i}:: 1\n"))).Count());

    // ---- As sections

    private static string[] ValuesOf(string markdown, string name)
        => [.. MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5)).Sections[name].Select(part => markdown[part.Start..part.End])];

    [Fact]
    public void The_values_of_a_field_are_a_section()
    {
        const string markdown = "# A\nPhone:: 1\ntext\nphone::\ntwo\n# B\nin it\n::\nphone::\nphone:: 3\n# C";

        Assert.Equal(["1", "two\n# B\nin it\n", "3"], ValuesOf(markdown, "phone"));
        Assert.Equal(["in it\n"], ValuesOf(markdown, "b"));
        Assert.Equal([markdown[4..^3]], ValuesOf(markdown, "a"));
    }

    [Fact]
    public void The_first_with_a_name_keeps_it()
    {
        Assert.Equal(["1"], ValuesOf("a:: 1\n# A\ntext", "a"));
        Assert.Equal(["text"], ValuesOf("a:: 1\n# A\ntext", "a-1"));
        Assert.Equal(["a:: 1\na:: 2"], ValuesOf("# A\na:: 1\na:: 2", "a"));
        Assert.Equal(["1", "2"], ValuesOf("# A\na:: 1\na:: 2", "a-1"));
    }

    [Fact]
    public void The_page_goes_to_the_first_value()
    {
        string html = Html("a::\n\na:: 1\n\na:: 2");

        Assert.Equal(1, Regex.Count(html, "id=\"user-content-a\""));
        Assert.Matches("<dt id=\"user-content-a\">a</dt>\\s*<dd>1</dd>", html);
    }

    [Fact]
    public void The_values_are_there_on_their_own_for_a_card()
    {
        List<string> values = Assert.Single(Render("# T\na:: *1*\nb::\n\ntext\n\nA::\n- x\n::\n\n## A\nmore").FieldValues, field => field.Key == "a").Value;

        Assert.Equal(2, values.Count);
        Assert.Equal("<p><em>1</em></p>\n", values[0]);
        Assert.StartsWith("<ul", values[1]);
        Assert.EndsWith("</ul>\n", values[1]);
    }

    [Fact]
    public void A_heading_in_a_value_is_not_the_title() => Assert.Equal("File", MarkdownTitles.Of("about::\n# Value\n::\n# File"));

    // ---- Elsewhere

    [Theory]
    [InlineData("born:: 1990", "**born:** 1990")]
    [InlineData("# T\na:: 1\nb:: ++2++\ntext\n", "# T\n\n**a:** 1\\\n**b:** <ins>2</ins>\n\ntext\n")]
    [InlineData("a::  1  \r\nb:: 2\r\n", "**a:** 1\\  \r\n**b:** 2\r\n")]
    [InlineData("about::\nx\n\ny\n::\nb:: 1", "**about:**\n\nx\n\ny\n\n**b:** 1")]
    [InlineData("about::\n\nx\n::\n\ntext", "**about:**\n\nx\n\ntext")]
    [InlineData("a:: 1\nb::\nx\n::", "**a:** 1\\\n**b:**\n\nx\n")]
    [InlineData("a::\nb:: 1\nc::\n::\nd:: 2\ne::", "**b:** 1\\\n**d:** 2\n")]
    [InlineData("text\na::\nmore", "text\n\nmore")]
    [InlineData("text\n\na::\n\nmore", "text\n\n\nmore")]
    [InlineData("text\na::\nb:: 1", "text\n\n**b:** 1")]
    public void Elsewhere_the_names_are_bold(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    // ---- Hostile

    public static TheoryData<string, string> SlowTexts => new()
    {
        { "empty fields", string.Concat(Enumerable.Repeat("a::\n\n", 200_000)) },
        { "colons", string.Concat(Enumerable.Repeat("::\n", 200_000)) },
        { "a long name", new string('a', 1_000_000) + ":: 1" },
        { "spaces", "a:: x" + new string(' ', 1_000_000) + "x" },
        { "fences", "a::\n" + string.Concat(Enumerable.Repeat("```\n::\n", 100_000)) },
        { "fields between paragraphs", string.Concat(Enumerable.Repeat("a:: 1\n\nb\n\n", 40_000)) }
    };

    [Theory]
    [MemberData(nameof(SlowTexts))]
    public void No_text_takes_long(string what, string markdown)
    {
        Stopwatch watch = Stopwatch.StartNew();
        _ = MarkdownRenderer.Render(markdown, "notes.example", mostTime: TimeSpan.FromSeconds(30));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{what} took {watch.Elapsed}");
    }
}
