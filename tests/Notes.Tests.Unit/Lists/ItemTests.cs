using Notes.Features.Lists;
using Notes.Features.Markdown;

namespace Notes.Tests.Unit.Lists;

/// <summary>The items of a list (docs/usage/lists.md): what a new one has in it, whether one follows the definition, and how it is shown.</summary>
public sealed class ItemTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    // ---- A new item

    [Fact]
    public void A_new_item_has_the_fields_with_their_defaults()
        => Assert.Equal("# \n\nborn:: \nstatus:: friend\nphone:: \n\nabout::\n\n::\n", NewItem.TextFor(ListsInTest.Define("""
            "born": "line", "status": { "type": "line", "default": "friend" }, "phone": "line", "about": "text"
            """)));

    [Fact]
    public void Several_defaults_and_longer_ones_are_written_where_the_definition_has_them()
        => Assert.Equal("# \n\nabout::\nOne\n\nTwo\n::\n\npet:: Rex\npet:: Tom\n\nmore::\n\n::\n", NewItem.TextFor(ListsInTest.Define("""
            "about": { "type": "text", "default": "One\n\nTwo\n" }, "pet": { "type": "line", "many": true, "default": ["Rex", "Tom"] }, "more": "text"
            """)));

    [Fact]
    public void Without_fields_there_is_only_the_heading()
        => Assert.Equal("# \n", NewItem.TextFor(ListsInTest.Define("")));

    [Fact]
    public void A_new_item_follows_the_definition_unless_something_is_required()
    {
        ListDefinition definition = ListsInTest.Define("""
            "a": "line", "b": { "type": "text", "default": "# Heading\n\n- one" }, "c": { "type": "line", "many": true, "default": ["1", "2"] }
            """);
        Assert.Empty(ProblemsOf(NewItem.TextFor(definition), definition));
    }

    // ---- Following the definition

    private IEnumerable<(int Line, string Text)> ProblemsOf(string text, ListDefinition definition)
        => new ItemChecker(ListsInTest.StoreOf(_notes), new NamedReasons()).ProblemsOf(text, definition).Select(problem => (problem.Line, problem.Text));

    /// <summary>The reasons by name, so that the tests don't depend on how they are worded.</summary>
    private sealed class NamedReasons : ListTexts
    {
        public override string HasNoValue(string field) => "empty " + field;
        public override string IsMissing(string field) => "missing " + field;
        public override string DoesNotFit(string field, string why) => $"{why} {field}";
        public override string HasSeveralLines(IReadOnlyList<string> types) => "lines";
        public override string IsThereTwice(string field) => "twice " + field;
        public override string IsNoField(string field) => "unknown " + field;
    }

    private const string Fields = """
        "born": { "type": "line", "required": true }, "pet": { "type": "line", "many": true }, "about": "text"
        """;

    [Theory]
    [InlineData("# John\n\nborn:: 1990\npet:: Rex\npet:: Tom\n\nabout::\n\nLong\n::\n")]
    [InlineData("Born:: 1990\npet::\nabout:: short")]
    // Text and code around them don't matter
    [InlineData("Some text\nborn:: 1990\nmore text\n\n```\nother:: x\n```\n\\other:: y")]
    public void An_item_that_follows_it(string text)
        => Assert.Empty(ProblemsOf(text, ListsInTest.Define(Fields)));

    [Fact]
    public void An_item_that_does_not_has_each_reason_with_its_line()
    {
        Assert.Equal([(1, "missing born")], ProblemsOf("# John\n", ListsInTest.Define(Fields)));
        Assert.Equal([(3, "empty born")], ProblemsOf("# John\n\nborn:: \n", ListsInTest.Define(Fields)));
        Assert.Equal([(2, "twice born"), (4, "unknown phone"), (5, "lines pet")],
            ProblemsOf("born:: 1\nborn:: 2\n\nphone:: 3\npet::\nRex\n::\n", ListsInTest.Define(Fields)));
    }

    [Fact]
    public void Only_markdown_files_directly_in_the_list_are_items()
    {
        _ = _notes.Files.File("people/" + ListDefinitions.FileName, ListDefinitions.Of(Fields));
        _ = _notes.Files.File("people/below/a.md");
        ItemChecker checker = new(ListsInTest.StoreOf(_notes), new ListTexts());

        Assert.NotEmpty(checker.ProblemsOf(_notes.P("people/a.md"), "")!);
        Assert.Null(checker.ProblemsOf(_notes.P("people/a.txt"), ""));
        Assert.Null(checker.ProblemsOf(_notes.P("people/below/a.md"), ""));
        Assert.Null(checker.ProblemsOf(_notes.P("a.md"), ""));
    }

    // ---- Shown

    [Fact]
    public void A_field_is_shown_by_its_title_with_its_description_as_text()
    {
        ListDefinition definition = ListsInTest.Define("""
            "born": { "type": "line", "title": "<b>Birthday</b>", "description": "\"When\" <i>" }, "phone": "line"
            """);
        RenderedMarkdown shown = MarkdownRenderer.Render("Born:: 1990\nphone:: 1\nother:: 2", "notes.test",
            lists: new Dictionary<string, ListDefinition> { [""] = definition });

        Assert.Contains("<abbr title=\"&quot;When&quot; &lt;i&gt;\">&lt;b&gt;Birthday&lt;/b&gt;</abbr></dt>", shown.Html);
        Assert.Contains(">phone</dt>", shown.Html);
        Assert.Contains(">other</dt>", shown.Html);
        // Its section keeps the name, which links have
        Assert.Contains("id=\"user-content-born\"", shown.Html);
        Assert.True(shown.HasAbbreviations);
    }
}
