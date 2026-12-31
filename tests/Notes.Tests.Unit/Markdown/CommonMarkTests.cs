using Markdig;
using Notes.Features.Keywords;
using Notes.Features.Markdown;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Tests.Unit.Markdown;

/// <summary>A file as Markdown for elsewhere (docs/usage/commonmark.md).</summary>
public sealed class CommonMarkTests
{
    private const string Site = "https://notes.example";

    private static string? TranslateAtMost(string markdown, int mostCharacters, IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null)
        => MarkdownRenderer.Translate(new MarkdownSource(markdown, "docs"), new FullAddresses(new Uri(Site + "/docs/page.md"), "raw"),
            TimeSpan.FromSeconds(30), mostCharacters, references);

    private static string Translate(string markdown, IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null)
        => TranslateAtMost(markdown, 10_000_000, references)!;

    [Theory]
    [InlineData("# Title\n\nSome *text*, **bold** `code <b>` and __more__.\n\n* a\n* b\n\n1) x\n2) y\n\n> quote\n\n---\n\n    code <b>\n")]
    [InlineData("| a | b |\n|---|:-:|\n| 1 | ~~2~~ |\n\n- [x] done\n- [ ] todo\n")]
    [InlineData("> [!NOTE]\n> Text\n\nNote[^1] and $a<b$\n\n[^1]: The note.\n\n$$\na<b\n$$\n\n```mermaid\na --> b <c>\n```\n")]
    [InlineData("a two spaces  \nb backslash\\\nc \\<b> 1 < 2 <https://x.example> &amp; <a@x.example>")]
    [InlineData("[x](https://x.example/a(b)) [y](#section) [z][z] https://x.example\n\n[z]: <https://x.example/z> \"T\"")]
    [InlineData("- a\n\n  second paragraph\n- b\n  - c\n")]
    [InlineData("")]
    [InlineData("Windows\r\n\r\n- a\r\n- b\r\n")]
    public void What_means_the_same_elsewhere_stays_as_it_is(string markdown) => Assert.Equal(markdown, Translate(markdown));

    [Theory]
    [InlineData("++a++ ==b== ~c~ ^d^ \"\"e\"\" ::f::", "<ins>a</ins> <mark>b</mark> <sub>c</sub> <sup>d</sup> <cite>e</cite> f")]
    [InlineData("**a ==b *c*==**", "**a <mark>b *c*</mark>**")]
    [InlineData(":joy: :) `:joy:`", "😂 :) `:joy:`")]
    [InlineData("a\nb\nc", "a\\\nb\\\nc")]
    [InlineData("a\r\nb", "a\\\r\nb")]
    [InlineData("> a\n> b", "> a\\\n> b")]
    [InlineData("> [!TIP]\n> a\n> b", "> [!TIP]\n> a\\\n> b")]
    [InlineData("<b>a</b> <!-- c -->\n\n<div>\n", "\\<b>a\\</b> \\<!-- c -->\n\n\\<div>\n")]
    [InlineData("<javascript:alert(1)>", "\\<javascript:alert(1)>")]
    public void Text_and_marks(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    [Fact]
    public void A_backslash_that_makes_a_word_ordinary_text_goes_as_it_would_be_shown()
    {
        Assert.Equal("a word \\@john C:\\other [x](https://notes.example/docs/word)", Translate("a \\word \\@john C:\\other [x](\\word)"));
        Assert.Equal("[x](https://example.com) [x](<>)", Translate("[x](\\https://example.com) [x](\\javascript:alert(1))"));
        // What it would be something else without stays as it is meant
        Assert.Equal("1\\. April\nhttps\\://example.com www\\.example.com 1.5", Translate("\\1. April\n\\https://example.com \\www.example.com \\1.5").Replace("April\\\n", "April\n"));
    }

    [Theory]
    [InlineData(". a\n. b\n. c", "1. a\n2. b\n3. c")]
    [InlineData("5. a\n. b", "5. a\n6. b")]
    [InlineData(". a\n  more\n  - x\n    . y\n      z\n. b\nlazy", "1. a\\\n   more\n   - x\n     1. y\\\n        z\n2. b\\\nlazy")]
    [InlineData("> . a\n>   - x\n> . b", "> 1. a\n>    - x\n> 2. b")]
    [InlineData(". a\n\n  ```\n  code\n\n  more\n  ```", "1. a\n\n   ```\n   code\n\n   more\n   ```")]
    [InlineData("- a\n- b\n\n- c", "- a\n- b\n\n<!-- -->\n\n- c")]
    [InlineData(". a\n\n. b\n\n\n. c", "1. a\n\n<!-- -->\n\n2. b\n\n\n<!-- -->\n\n3. c")]
    [InlineData("> - a\n>\n> - b", "> - a\n>\n> <!-- -->\n>\n> - b")]
    [InlineData(". x\n  - a\n\n  - b", "1. x\n   - a\n\n   <!-- -->\n\n   - b")]
    [InlineData("- a\n\n* b", "- a\n\n* b")]
    public void Lists(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    [Fact]
    public void Numbers_of_several_digits_move_what_is_in_them_further()
    {
        string translated = Translate(string.Concat(Enumerable.Repeat(". a\n  - b\n", 10)));

        Assert.Contains("\n9. a\n   - b\n10. a\n    - b\n", translated);
    }

    [Theory]
    [InlineData("## My title {#prices}", "<a id=\"prices\"></a>\n\n## My title")]
    [InlineData("text\n## T {#pp}\nmore", "text\n\n<a id=\"pp\"></a>\n\n## T\nmore")]
    [InlineData("> # T {#pp}", "> <a id=\"pp\"></a>\n>\n> # T")]
    [InlineData("- # T {#pp}", "- # <a id=\"pp\"></a>T")]
    [InlineData("# T {.red onclick=x}", "# T")]
    public void Names_of_sections(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    [Theory]
    [InlineData(":::warning\na\nb\n:::\nnext", "> [!WARNING]\n> a\\\n> b\n\nnext")]
    [InlineData(":::info Title\na\n\n- b\n:::", "> [!NOTE]\n> a\n>\n> - b\n")]
    [InlineData(":::DANGER\na\n:::", "> [!CAUTION]\n> a\n")]
    [InlineData(":::other\na\n:::", ">\n> a\n")]
    [InlineData("- x\n  :::tip\n  a\n\n  b\n  :::\n- y", "- x\n  > [!TIP]\n  > a\n  >\n  > b\n- y")]
    [InlineData("> q\n:::tip\na\n:::", "> q\n\n> [!TIP]\n> a\n")]
    [InlineData("::::note\na\n:::tip\nb\n:::\nc\n::::", "> [!NOTE]\n> a\n> > [!TIP]\n> > b\n> \n> c\n")]
    [InlineData(". x\n\n  :::tip\n  a\n  :::", "1. x\n\n   > [!TIP]\n   > a\n")]
    [InlineData(":::tip\n. a\n\n. b\n:::", "> [!TIP]\n> 1. a\n>\n> <!-- -->\n>\n> 2. b\n")]
    public void Boxes(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    [Theory]
    [InlineData("^^^\n![a](https://x.example/b.png)\n^^^ The *caption*", "![a](https://x.example/b.png)\n\n*The *caption**")]
    [InlineData("^^ Small\n^^ print", "<small>Small\\\nprint</small>")]
    [InlineData("*[W3C]: World \"Wide\" <Web>\n\nThe W3C.\n\n| W3C |\n|---|\n| W3C |",
        "\nThe <abbr title=\"World &quot;Wide&quot; &lt;Web&gt;\">W3C</abbr>.\n\n"
        + "| <abbr title=\"World &quot;Wide&quot; &lt;Web&gt;\">W3C</abbr> |\n|---|\n| <abbr title=\"World &quot;Wide&quot; &lt;Web&gt;\">W3C</abbr> |")]
    [InlineData("```\n*[W3C]: x\n```\n\n*[W3C]: y\n*[Unused]: z\n\nW3C", "```\n*[W3C]: x\n```\n\n\n<abbr title=\"y\">W3C</abbr>")]
    public void Captions_small_print_and_abbreviations(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    [Theory]
    [InlineData("a. x\nb. y ==z==", "<ol type=\"a\">\n<li>x</li>\n<li>y <mark>z</mark></li>\n</ol>")]
    [InlineData("Term\n:   What *it* is\n\nNext", "<dl>\n<dt>Term</dt>\n<dd>What <em>it</em> is</dd>\n</dl>\n\nNext")]
    [InlineData("> a. x\n> b. y", "> <ol type=\"a\">\n> <li>x</li>\n> <li>y</li>\n> </ol>")]
    [InlineData("a. ```\n   a\n\n   b\n   ```", "<ol type=\"a\">\n<li>\n<pre><code>a\n&#10;b\n</code></pre>\n</li>\n</ol>")]
    [InlineData("a. [link](b.md)", "<ol type=\"a\">\n<li><a href=\"https://notes.example/docs/b.md\">link</a></li>\n</ol>")]
    public void What_only_html_can_show(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    [Fact]
    public void A_table_of_lines_is_html_without_anything_of_the_page()
    {
        string translated = Translate("+---+---+\n| a | b |\n+===+===+\n| c | ![v](v.mp4) |\n+---+---+\n");

        Assert.StartsWith("<table>", translated);
        Assert.Contains("c</td>", translated);
        Assert.DoesNotContain("data-", translated);
        Assert.DoesNotContain("+---", translated);
    }

    [Theory]
    [InlineData("[a](b.md) [c](/d/e.md#f) [g](../h i.md)", "[a](https://notes.example/docs/b.md) [c](https://notes.example/d/e.md#f) [g](../h i.md)")]
    [InlineData("[g](<../h i (1).md> \"T\")", "[g](https://notes.example/h%20i%20%281%29.md \"T\")")]
    [InlineData("![a](b.png) ![clip](c.mp4) ![](my%20song.mp3)",
        "![a](https://notes.example/docs/b.png?raw) [clip](https://notes.example/docs/c.mp4) [my song.mp3](https://notes.example/docs/my%20song.mp3)")]
    [InlineData("[a][r] ![b][i]\n\n[r]: ./r.md 'T'\n[i]: i.png",
        "[a][r] ![b][i]\n\n[r]: https://notes.example/docs/r.md 'T'\n[i]: https://notes.example/docs/i.png?raw")]
    [InlineData("[a](javascript:alert(1)) [b](?history)", "[a](<>) [b](https://notes.example/docs/page.md?history)")]
    public void Links(string markdown, string expected) => Assert.Equal(expected, Translate(markdown));

    private static readonly Dictionary<WrittenReference, ReferenceTarget?> References = new()
    {
        [new("docs", "./a_b.md")] = new("/docs/a_b.md", "shown.md"),
        [new("docs", "./missing.md")] = null,
        [new("docs", "./missing<b>.md")] = null,
        [new("docs", "@john", IsKeyword: true)] = new("/people/john.md") { Keyword = new(ReferenceType.Default, "John *D*", IncludeWhitespace: true) },
        [new("docs", "@colored", IsKeyword: true)] = new("/c.md") { Keyword = new(ReferenceType.Default, null, true) { PreviewColor = new KeywordColor(0xC2185B) } },
        [new("docs", "@tight", IsKeyword: true)] = new("/t.md") { Keyword = new(ReferenceType.Default, null, IncludeWhitespace: false) }
    };

    [Theory]
    [InlineData("See ./a_b.md.", "See [./a_b.md](https://notes.example/docs/a_b.md).")]
    [InlineData("See ./missing.md and <./missing.md>", "See ./missing.md and \\<./missing.md>")]
    [InlineData("@john and @someone", "[John \\*D\\*](https://notes.example/people/john.md) and @someone")]
    [InlineData("a @tight b", "a[@tight](https://notes.example/t.md)b")]
    [InlineData("a. @colored", "<ol type=\"a\">\n<li><a href=\"https://notes.example/c.md\">@colored</a></li>\n</ol>")]
    [InlineData("[the *file*](./a_b.md:default \"T\")", "[the *file*](https://notes.example/docs/a_b.md \"T\")")]
    [InlineData("[the *file*](./missing.md:default)", "the *file*")]
    [InlineData("[see ./a_b.md](https://x.example)", "[see ./a_b.md](https://x.example)")]
    [InlineData("a. ./a_b.md ./missing.md", "<ol type=\"a\">\n<li><a href=\"https://notes.example/docs/a_b.md\">./a_b.md</a> ./missing.md</li>\n</ol>")]
    public void References_to_entries(string markdown, string expected) => Assert.Equal(expected, Translate(markdown, References));

    /// <summary>
    /// The translation, shown by an app that knows CommonMark and GitHub's Markdown, has no script in it, whatever the file says: raw HTML is
    /// on there.
    /// </summary>
    [Theory]
    [InlineData("<script>alert(1)</script>\n\n<img src=x onerror=alert(1)>")]
    [InlineData("\\\\<script>alert(1)</script> &lt;script>")]
    [InlineData("*[A\"><script>]: \"><script>x</script>\n\nA\"><script>")]
    [InlineData("*[AB]: \"><script>x</script>\n\nAB")]
    [InlineData("# T {#\"><script>}\n\n# T {#a\"onclick=x}")]
    [InlineData("a. <script>x</script> [x](javascript:alert(1)) <javascript:x>\n\nT <script>\n:   <script>")]
    [InlineData("> <script>\n\n- <script>\n\n| <script> |\n|---|\n| <script> |")]
    [InlineData("^^ <script>\n\n^^^\n<script>\n^^^ <script>\n\n:::<script>\n<script>\n:::")]
    [InlineData("++<script>++ [<script>](x) ![<script>](y)")]
    public void Nothing_in_the_file_becomes_html_elsewhere(string markdown)
    {
        string html = Elsewhere(Translate(markdown));

        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img src=x", html);
        Assert.DoesNotContain("href=\"javascript", html);
        Assert.DoesNotMatch("<[^>\"]*(\"[^\"]*\"[^>\"]*)*\\sonclick", html);
    }

    [Fact]
    public void A_list_with_gaps_is_two_tight_lists_elsewhere()
    {
        string html = Elsewhere(Translate(". a\n. b\n\n. c"));

        Assert.Equal("<ol>\n<li>a</li>\n<li>b</li>\n</ol>\n<!-- -->\n<ol start=\"3\">\n<li>c</li>\n</ol>\n", html);
    }

    [Fact]
    public void One_that_would_get_too_long_is_none()
    {
        string markdown = "*[AB]: " + new string('x', 1000) + "\n\n" + string.Concat(Enumerable.Repeat("AB ", 1000));

        Assert.Null(TranslateAtMost(markdown, 100_000));
        Assert.NotNull(TranslateAtMost(markdown, 2_000_000));
    }

    private static string Elsewhere(string markdown)
        => Markdig.Markdown.ToHtml(markdown, new MarkdownPipelineBuilder().UsePipeTables().UseTaskLists().Build());
}
