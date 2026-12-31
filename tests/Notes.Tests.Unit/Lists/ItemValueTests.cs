using System.Text.RegularExpressions;
using Notes.Features.Keywords;
using Notes.Features.Lists;
using Notes.Features.Markdown;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Lists;

/// <summary>How the values of an item are shown in the rendered file, by the types of their fields (docs/administration/lists.md, Types).</summary>
public sealed class ItemValueTests
{
    /// <summary>The value of the field, with entries that the references lead to.</summary>
    private static string Shown(string field, string value, params (string Written, ReferenceTarget? Target)[] targets)
    {
        Dictionary<WrittenReference, ReferenceTarget?> references = targets.ToDictionary(
            target => new WrittenReference("", target.Written, IsKeyword: !target.Written.Contains('/')), target => target.Target);
        RenderedMarkdown rendered = MarkdownRenderer.Render($"x::{value}\n", "notes.test", references: references,
            lists: new Dictionary<string, ListDefinition> { [""] = ListsInTest.Define($"\"x\": {field}") });
        return Regex.Match(rendered.Html, "<dd[^>]*>(.*?)</dd>", RegexOptions.Singleline).Groups[1].Value.Trim();
    }

    private const string Reference = "\"reference\"";

    private static ReferenceTarget Rex => new("/dogs/rex.md", "rex.md") { EntryPath = "dogs/rex.md", IsOpen = true, HasCard = true, EntryTitle = "Rex <the> dog" };

    private static string AsWritten(string text) => $"<span class=\"value-as-written\">{text}</span>";
    private static string InRed(string text) => $"<span class=\"value-as-written value-that-does-not-fit\">{text}</span>";

    [Fact]
    public void Only_text_is_Markdown()
    {
        Assert.Equal("<em>a</em>", Shown("\"line\"", " *a*"));
        Assert.Equal(AsWritten("*a*  &lt;b&gt; $x$"), Shown("\"string\"", " *a*  <b> $x$"));
        Assert.Equal(AsWritten("1.50"), Shown("\"decimal\"", " 1.50"));
        Assert.Equal(AsWritten("*"), Shown("\"char\"", " *"));
        Assert.Equal(AsWritten("./a.md"), Shown("\"string\"", " ./a.md", ("./a.md", Rex)));
        Assert.Contains("fa-check", Shown("\"bool\"", " true"));
        Assert.Contains("fa-xmark", Shown("\"bool\"", " false"));
    }

    [Fact]
    public void What_does_not_fit_is_red_as_it_is_written()
    {
        Assert.Equal(InRed("*soon*"), Shown("\"DateOnly\"", " *soon*"));
        Assert.Contains(InRed("**a**\n\n- b"), Shown("\"string\"", "\n**a**\n\n- b\n::"));
        // Text stays readable, whatever the type says about its lines
        Assert.Contains("<strong>a</strong>", Shown("\"line\"", "\n**a**\n\nb\n::"));
    }

    [Fact]
    public void A_reference_is_a_link_with_the_title_of_the_entry()
    {
        Assert.Equal("<a href=\"/dogs/rex.md\" data-card=\"true\">Rex &lt;the&gt; dog</a>", Shown(Reference, " ./rex.md", ("./rex.md", Rex)));
        Assert.Equal("<a href=\"/dogs/rex.md\" data-card=\"true\">Rex &lt;the&gt; dog</a>", Shown(Reference, " @rex", ("@rex", Rex)));
        // Of what a password locks, nothing is said
        Assert.Equal("<a href=\"/a\">./a</a>", Shown(Reference, " ./a", ("./a", new ReferenceTarget("/a") { EntryPath = "a" })));
    }

    [Fact]
    public void Of_several_types_each_value_is_shown_as_what_it_is()
    {
        const string either = "[\"line\", \"reference\", \"bool\"]";
        Assert.Equal("<a href=\"/dogs/rex.md\" data-card=\"true\">Rex &lt;the&gt; dog</a>", Shown(either, " @rex", ("@rex", Rex)));
        Assert.Contains("fa-check", Shown(either, " true"));
        Assert.Equal("my <em>dog</em>", Shown(either, " my *dog*"));
        // In a text, a reference is what it is anywhere else
        Assert.Contains("class=\"reference\"", Shown(either, " my ./rex.md", ("./rex.md", Rex)));
        Assert.Equal(AsWritten("my ./rex.md"), Shown("[\"string\", \"reference\"]", " my ./rex.md", ("./rex.md", Rex)));
        Assert.Equal(InRed("soon"), Shown("[\"DateOnly\", \"DateTime\"]", " soon"));
    }

    [Fact]
    public void A_word_that_is_no_keyword_is_the_next_type_it_fits()
    {
        Assert.Equal("Vienna", Shown("[\"reference\", \"line\"]", " Vienna"));
        Assert.Equal(AsWritten("Vienna"), Shown("[\"reference\", \"string\"]", " Vienna"));
        Assert.Equal(InRed("Vienna"), Shown("[\"reference\", \"int\"]", " Vienna"));
        // A path is always meant as one
        Assert.Equal(InRed("./rex.md"), Shown("[\"reference\", \"line\"]", " ./rex.md", ("./rex.md", null)));
    }

    [Fact]
    public void What_leads_nowhere_or_elsewhere_is_red()
    {
        Assert.Equal(InRed("./rex.md"), Shown(Reference, " ./rex.md", ("./rex.md", null)));
        Assert.Equal(InRed("rex"), Shown(Reference, " rex")); // (no keyword, for who reads it)
        Assert.Equal(InRed("my ./rex.md"), Shown(Reference, " my ./rex.md", ("./rex.md", Rex)));

        const string toDogs = """{ "type": "reference", "to": ["/cats", "./Dogs"] }""", toCats = """{ "type": "reference", "to": ["/cats", "/"] }""";
        Assert.StartsWith("<a ", Shown(toDogs, " ./rex.md", ("./rex.md", Rex)));
        Assert.Equal(InRed("./rex.md"), Shown(toCats, " ./rex.md", ("./rex.md", Rex)));
        Assert.StartsWith("<a ", Shown(toCats, " ./a.md", ("./a.md", Rex with { EntryPath = "a.md" })));
    }

    [Fact]
    public void What_is_written_closest_to_the_reference_says_how_it_is_shown()
    {
        const string card = "class=\"reference\"";
        ReferenceTarget keyword = Rex with { Keyword = new KeywordDisplay(ReferenceType.Default, "Good dog", true) };
        const string styled = """{ "type": "reference", "referenceType": { "type": "link", "title": "Dog" } }""";

        // The defaults, the keyword, the field, the item
        Assert.DoesNotContain(card, Shown(Reference, " @rex", ("@rex", Rex with { Keyword = new KeywordDisplay(null, null, true) })));
        string byKeyword = Shown(Reference, " @rex", ("@rex", keyword));
        Assert.Contains(card, byKeyword);
        Assert.Contains(">Good dog</a>", byKeyword);
        Assert.Equal("<a href=\"/dogs/rex.md\" data-card=\"true\">Dog</a>", Shown(styled, " @rex", ("@rex", keyword)));
        Assert.Contains(card, Shown(styled, " @rex:default", ("@rex", keyword)));
        // null is the title of the entry, whatever the keyword says
        Assert.Contains(">Rex &lt;the&gt; dog</a>", Shown("""{ "type": "reference", "referenceType": { "title": null } }""", " @rex", ("@rex", keyword)));
    }

    [Fact]
    public void The_color_of_the_field_counts_before_that_of_the_keyword()
    {
        ReferenceTarget keyword = Rex with { Keyword = new KeywordDisplay(null, null, true) { PreviewColor = new KeywordColor(0xC2185B) } };
        static string Field(string color) => $$"""{ "type": "reference", "referenceType": { "previewColor": {{color}} } }""";

        Assert.Contains("--on-light:#c2185b;", Shown(Reference, " @rex", ("@rex", keyword)));
        Assert.Contains("--on-light:#00008b;", Shown(Field("\"#00008b\""), " @rex", ("@rex", keyword)));
        Assert.Contains("--on-light:#00008b;", Shown(Field("\"#00008b\""), " ./rex.md", ("./rex.md", Rex)));
        // null is the usual color, whatever the keyword says
        Assert.DoesNotContain("style", Shown(Field("null"), " @rex", ("@rex", keyword)));
    }
}
