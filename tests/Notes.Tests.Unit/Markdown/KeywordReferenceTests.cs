using System.Diagnostics;
using Notes.Features.Keywords;
using Notes.Features.Markdown;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Tests.Unit.Markdown;

/// <summary>How keywords are written in a markdown file, and how they are shown (docs/usage/references.md).</summary>
[Collection(nameof(TimedTests))]
public sealed class KeywordReferenceTests
{
    private static readonly string[] Known = ["@john", "word", "_under_", "C+", "&co", "👍", "twice", "john.md", "www.x.com", "red"];

    private static readonly KeywordsInText Keywords = new([.. Known.Select(name => name[0]).Distinct()], (_, text, _) => Known.Any(name => text == name || text.StartsWith(name + "#")));

    private static List<EntryReference> In(string markdown, KeywordsInText? keywords = null)
        => [.. MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5), keywords ?? Keywords).References.Select(found => found.Reference)];

    private static string Render(string markdown, KeywordDisplay? display = null)
        => MarkdownRenderer.Render(markdown, "notes.example", references: In(markdown).Distinct().ToDictionary(reference => reference.In(new SourceFile("", null)),
            reference => reference.Text == "red" ? null
                : new ReferenceTarget("/to", "shown.md") { HasCard = true, Keyword = reference.IsKeyword ? display ?? new KeywordDisplay(ReferenceType.Default, null, true) : null })).Html.Trim();

    private static string Card(string text) => $"<a href=\"/to\" class=\"reference\">{text}</a>";

    [Theory]
    [InlineData("Ask @john about it", "Ask {@john} about it")]
    [InlineData("@john", "{@john}")]
    [InlineData("Ask @john.", "Ask {@john}.")]
    [InlineData("Ask @john, or @john!", "Ask {@john}, or {@john}!")]
    [InlineData("(see @john)", "(see {@john})")]
    [InlineData("(<@john>)", "({@john})")]
    [InlineData("< @john >s", "{@john}s")]
    [InlineData("a word in it", "a {word} in it")]
    [InlineData("_under_ too", "{_under_} too")]
    [InlineData("in C+ and C+#part", "in {C+} and {C+#part}")]
    [InlineData("&co 👍", "{&amp;co} {👍}")]
    [InlineData("www.x.com", "{www.x.com}")]
    [InlineData("\\\\@john", "\\{@john}")]
    [InlineData("[some text](@john)", "{some text}")]
    [InlineData("[some text](john.md)", "{some text}")]
    [InlineData("[some text][j]\n\n[j]: @john", "{some text}")]
    public void A_keyword_on_its_own_is_a_reference(string markdown, string expected)
        => Assert.Equal("<p data-source-line=\"1\" data-source-column=\"1\">" + System.Text.RegularExpressions.Regex.Replace(expected, "\\{(.*?)\\}", match => Card(match.Groups[1].Value)) + "</p>",
            Render(markdown));

    [Theory]
    [InlineData("x@john")]
    [InlineData("@johnny @John")]
    [InlineData("(@john)")]
    [InlineData("**@john**")]
    [InlineData("\\@john")]
    [InlineData("\\word")]
    [InlineData("\\👍")]
    [InlineData("\\C+#part")]
    [InlineData("\\word:link, <\\word>")]
    [InlineData("[x](\\@john)")]
    [InlineData("[x](\\john.md)")]
    [InlineData("[x](<\\john.md:link>)")]
    [InlineData("[x][j]\n\n[j]: \\john.md")]
    [InlineData("[x](\\\\john.md)")]
    [InlineData("`@john` and\n\n    @john")]
    [InlineData("```\n@john\n```")]
    [InlineData("$ @john $")]
    [InlineData("![x](@john)")]
    [InlineData("words sword")]
    [InlineData("[x](/@john)")]
    public void Anything_else_is_not(string markdown) => Assert.Empty(In(markdown));

    /// <summary>The HTML in which only those keywords count that are there.</summary>
    private static string RenderWithFound(string markdown)
    {
        var (references, _, _) = MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(5), Keywords);
        return Between(MarkdownRenderer.Render(markdown, "notes.example", references: references.Select(found => found.Reference)
            .Select(reference => reference.In(new SourceFile("", null))).Distinct()
            .ToDictionary(written => written, ReferenceTarget? (_) => new ReferenceTarget("/to", "shown.md") { HasCard = true })).Html.Trim());
    }

    [Theory]
    [InlineData("\\@john", "@john")]
    [InlineData("\\word", "word")]
    [InlineData("a \\word, \\word:link.", "a word, word:link.")]
    [InlineData("\\👍 \\C+#part", "👍 C+#part")]
    [InlineData("\\_under_ \\&co \\www.x.com", "_under_ &amp;co www.x.com")]
    [InlineData("\\<word> <\\word> < \\word >", "&lt;word&gt; &lt;word&gt; &lt; word &gt;")]
    [InlineData("\\<@john> <\\@john>", "&lt;@john&gt; &lt;@john&gt;")]
    [InlineData("\\\\\\word", "\\word")]
    [InlineData("\\word:: x", "word:: x")]
    [InlineData("[x](\\john.md) [x](<\\john.md>)", "<a href=\"john.md\">x</a> <a href=\"john.md\">x</a>")]
    [InlineData("[x](\\@john)", "<a href=\"@john\">x</a>")]
    [InlineData("**\\word** (\\word) \"\\word\" „\\word“ [\\word](/a)", "<strong>word</strong> (word) &quot;word&quot; „word“ <a href=\"/a\">word</a>")]
    [InlineData("a\n\\word\n\\word", "a<br />\nword<br />\nword")]
    // Of a word that is nothing without it, too
    [InlineData("\\other, \\other:link and \\words", "other, other:link and words")]
    [InlineData("\\1. April", "1. April")]
    [InlineData("\\https://example.com \\www.example.com", "https://example.com www.example.com")]
    [InlineData("[x](\\other) ![x](\\other.png)", "<a href=\"other\">x</a> <img src=\"other.png?raw\" alt=\"x\" />")]
    [InlineData("[x](\\javascript:alert(1)) [x](<\\javascript:alert(1)>)", "<a href=\"\">x</a> <a href=\"\">x</a>")]
    [InlineData("\\\\other", "\\other")]
    // Not in the middle of one, before whitespace, or in code and math
    [InlineData("C:\\word a\\word \\ word\\", "C:\\word a\\word \\ word\\")]
    [InlineData("`\\word` $\\alpha$", "<code>\\word</code> <span class=\"math\">\\(\\alpha\\)</span>")]
    public void A_backslash_makes_any_word_ordinary_text(string markdown, string expected)
        => Assert.Equal(expected, RenderWithFound(markdown));

    [Fact]
    public void Two_backslashes_are_one_and_a_reference()
        => Assert.Equal("\\" + Card("word") + " word", RenderWithFound("\\\\word \\word"));

    [Fact]
    public void It_is_found_wherever_text_is()
        => Assert.Equal(6, In("# @john\n\n- @john\n- [ ] @john\n\n> @john\n\n| a | b |\n|---|---|\n| @john | @john |").Count);

    [Fact]
    public void It_can_have_a_color_where_it_is_a_link_or_a_card()
    {
        KeywordDisplay colored = new(ReferenceType.Default, null, true) { PreviewColor = new KeywordColor(0xC2185B) };
        ReadableColors colors = ReadableColors.Of(colored.PreviewColor!.Value);
        string style = $"style=\"--on-light:#c2185b;--on-dark:{colors.OnDark}\"";

        Assert.Equal($"<a href=\"/to\" {style} class=\"reference reference-colored\">@john</a>", Between(Render("@john", colored)));
        Assert.Equal($"<a href=\"/to\" {style} class=\"reference-colored\" data-card=\"true\">@john</a>", Between(Render("@john:link", colored)));
        Assert.Equal($"<a href=\"/to\" {style} title=\"t\" class=\"reference reference-colored\">he</a>", Between(Render("[he](@john \"t\")", colored)));
        // Not where it is only text, or leads nowhere
        Assert.DoesNotContain("style", Render("[a <@john> b](https://example.com)", colored));
        Assert.DoesNotContain("style", Render("red", colored));
    }

    [Fact]
    public void A_type_can_follow_it()
    {
        Assert.Equal([new EntryReference("@john", ReferenceType.Link, true), new EntryReference("@john", ReferenceType.Inplace, true, true), new EntryReference("@john", ReferenceType.Default, true)],
            In("@john:link, <@john:inplace> [x](@john:default)"));
        Assert.Equal("<a href=\"/to\" data-card=\"true\">@john</a>", Between(Render("@john:link")));
        Assert.Equal("<a href=\"/to\" data-card=\"true\">@john</a>", Between(Render("@john", new KeywordDisplay(ReferenceType.Link, null, true))));
        Assert.Equal(Card("@john"), Between(Render("@john:default", new KeywordDisplay(ReferenceType.Link, null, true))));
    }

    private static string Between(string paragraph) => paragraph[(paragraph.IndexOf('>') + 1)..^"</p>".Length];

    [Fact]
    public void One_that_is_not_known_changes_nothing_about_the_text()
    {
        const string Markdown = "_under_ @john [x](john.md) <@john> www.x.com **bold**\n\n# _under_";

        Assert.Equal(MarkdownRenderer.Render(Markdown, "h").Html, MarkdownRenderer.Render(Markdown, "h", references: new Dictionary<WrittenReference, ReferenceTarget?>
            { [new WrittenReference("", "other", true)] = null }).Html);
        Assert.Contains("<em>under</em>", MarkdownRenderer.Render(Markdown, "h").Html);
    }

    [Theory]
    [InlineData("#phone", true)]
    [InlineData("#way-there", true)]
    [InlineData("$title", true)]
    [InlineData("$fileName", true)]
    [InlineData("#", false)]
    [InlineData("##phone", false)]
    [InlineData("$", false)]
    [InlineData("$filename", false)]
    [InlineData("$5", false)]
    [InlineData("title", false)]
    public void A_part_of_the_file_itself_starts_with_its_sign(string text, bool isOwnPart)
    {
        Assert.Equal(isOwnPart, EntryReference.IsOwnPart(text));
        // (The quick look before never misses one)
        Assert.True(!isOwnPart || EntryReference.MayOwnPartsBeIn($"a <{text}> b"));
        Assert.True(!isOwnPart || EntryReference.MayOwnPartsBeIn(text));
    }

    [Theory]
    [InlineData("# phone\n\n## Way there\n\n[x](./a.md#phone) @john#phone @john$title costs 5$ and $5")]
    public void An_ordinary_text_has_none(string markdown) => Assert.False(EntryReference.MayOwnPartsBeIn(markdown));

    [Fact]
    public void One_that_several_entries_have_is_red()
        => Assert.Equal("a <span class=\"reference-not-found\">red</span> b <span class=\"reference-not-found\">text</span>", Between(Render("a red b [text](red)")));

    [Fact]
    public void A_title_is_shown_in_its_place_but_not_in_that_of_other_text()
    {
        KeywordDisplay titled = new(ReferenceType.Link, "John <Doe>", true);

        Assert.Equal("<a href=\"/to\" data-card=\"true\">John &lt;Doe&gt;</a> <a href=\"/to\" data-card=\"true\">he</a>", Between(Render("@john [he](@john)", titled)));
        // The name of the section stays the same, whatever it is shown as
        Assert.Contains("id=\"user-content-john\"", Render("# @john", titled));
    }

    [Fact]
    public void The_spaces_around_it_can_be_left_out()
    {
        KeywordDisplay joined = new(ReferenceType.Link, null, false);

        Assert.Equal("a<a href=\"/to\" data-card=\"true\">@john</a>b", Between(Render("a  @john b", joined)));
        Assert.Equal("a<a href=\"/to\" data-card=\"true\">@john</a><a href=\"/to\" data-card=\"true\">word</a>b", Between(Render("a @john word b", joined)));
        Assert.Equal("a<br />\n<a href=\"/to\" data-card=\"true\">@john</a><br />\nb", Between(Render("a\n@john\nb", joined)));
    }

    [Fact]
    public void Texts_made_to_be_slow_are_not()
    {
        Stopwatch watch = Stopwatch.StartNew();
        foreach (string markdown in new[] { new string('@', 200_000), string.Concat(Enumerable.Repeat("<@", 100_000)), string.Concat(Enumerable.Repeat("@john\n", 30_000)),
                     string.Concat(Enumerable.Repeat("@x ", 100_000)), string.Concat(Enumerable.Repeat("\\word ", 50_000)),
                     "<" + new string(' ', 100_000) + string.Concat(Enumerable.Repeat("\\w", 50_000)), "@" + new string('#', 200_000) })
            _ = MarkdownRenderer.ReferencesIn(markdown, TimeSpan.FromSeconds(20), Keywords);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
    }
}
