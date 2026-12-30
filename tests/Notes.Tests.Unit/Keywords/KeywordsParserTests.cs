using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Keywords;

/// <summary>How the settings of keywords are read from a .keywords.json (docs/administration/keywords.md).</summary>
public sealed class KeywordsParserTests
{
    private static ParseResult<DirectoryKeywords> Parse(string settings, string file = "")
        => KeywordsParser.Parse($$"""{ "version": "{{KeywordsVersions.Current}}", {{(settings == "" ? "" : settings + ",")}} "files": [{ "name": "a.md"{{file}} }] }""");

    [Fact]
    public void Everything_is_optional()
    {
        foreach (string settings in new[] { "", "\"includeFrom\": null, \"default\": null, \"keywords\": []" })
        {
            DirectoryKeywords said = Parse(settings).Value!;
            Assert.Null(said.IncludeFrom);
            Assert.Null(said.Default);
            Assert.Empty(said.Own);
            Assert.Empty(said.Of("a.md"));
        }
    }

    [Fact]
    public void Everything_that_is_written_is_read()
    {
        DirectoryKeywords said = Parse("""
            "includeFrom": [{ "path": "." }, { "path": "/people", "recursive": true }],
            "default": { "recursive": true, "namePrefix": "@", "type": "link", "previewColor": null },
            "keywords": [{ "name": "team", "inherit": false, "type": "inplace", "title": "The team", "includeWhitespace": false,
                "requireExplicitTag": true, "editorColor": "#1a7F37", "previewColor": "#000001" }]
            """, ", \"keywords\": [{ \"name\": \"C+\" }, { \"name\": \"x\", \"title\": null }]").Value!;

        Assert.Equal([new KeywordSource(".", false), new KeywordSource("/people", true)], said.IncludeFrom);
        Assert.Equal(new KeywordDefault(true, "@", new KeywordStyle { Type = ReferenceType.Link, PreviewColor = new Written<KeywordColor?>(null) }), said.Default);
        Assert.Equal(new Keyword("team", false, new KeywordStyle
        {
            Type = ReferenceType.Inplace, Title = new Written<string?>("The team"), IncludeWhitespace = false, RequireExplicitTag = true,
            EditorColor = new KeywordColor(0x1a7f37), PreviewColor = new Written<KeywordColor?>(new KeywordColor(1))
        }), Assert.Single(said.Own));
        Assert.Equal([new Keyword("C+", true, new KeywordStyle()), new Keyword("x", true, new KeywordStyle { Title = new Written<string?>(null) })],
            said.Of("a.md"));
    }

    [Theory]
    [InlineData("\"color\": \"#000001\"", 1, 1, 1)]
    [InlineData("\"color\": \"#000001\", \"editorColor\": \"#000002\"", 2, 1, 1)]
    [InlineData("\"previewColor\": \"#000002\", \"color\": \"#000001\"", 1, 2, 1)]
    [InlineData("\"color\": \"#000001\", \"previewColor\": null", 1, null, 1)]
    [InlineData("\"inplaceColor\": \"#000002\", \"color\": \"#000001\"", 1, 1, 2)]
    [InlineData("\"color\": \"#000001\", \"inplaceColor\": null", 1, 1, null)]
    public void Color_is_short_for_the_other_colors_and_each_of_them_counts_before_it(string colors, int editor, int? preview, int? inplace)
    {
        KeywordStyle style = Assert.Single(Parse($"\"keywords\": [{{ \"name\": \"x\", {colors} }}]").Value!.Own).Style;
        Assert.Equal(new KeywordColor(editor), style.EditorColor);
        Assert.Equal(new Written<KeywordColor?>(preview is { } rgb ? new KeywordColor(rgb) : null), style.PreviewColor);
        Assert.Equal(new Written<KeywordColor?>(inplace is { } inplaceRgb ? new KeywordColor(inplaceRgb) : null), style.InplaceColor);
    }

    [Theory]
    [InlineData("\"keywords\": {}", "keywords:")]
    [InlineData("\"keywords\": [\"x\"]", "keywords[0]:")]
    [InlineData("\"keywords\": [{ \"type\": \"link\" }]", "keywords[0].name:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"colour\": 1 }]", "keywords[0].colour:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\" }, { \"name\": \"x\", \"type\": \"link\" }]", "keywords[1].name:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"type\": \"card\" }]", "keywords[0].type:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"type\": null }]", "keywords[0].type:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"title\": \"\" }]", "keywords[0].title:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"color\": null }]", "keywords[0].color:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"editorColor\": \"red\" }]", "keywords[0].editorColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"editorColor\": null }]", "keywords[0].editorColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"previewColor\": \"#12345g\" }]", "keywords[0].previewColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"inplaceColor\": \"red\" }]", "keywords[0].inplaceColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"inherit\": 1 }]", "keywords[0].inherit:")]
    [InlineData("\"default\": { \"namePrefix\": \"a b\" }", "default.namePrefix:")]
    [InlineData("\"default\": { \"name\": \"x\" }", "default.name:")]
    [InlineData("\"includeFrom\": [{ \"recursive\": true }]", "includeFrom[0].path:")]
    [InlineData("\"includeFrom\": [{ \"path\": \"/a/../b\" }]", "includeFrom[0].path:")]
    [InlineData("\"includeFrom\": [{ \"path\": \"a//b\" }]", "includeFrom[0].path:")]
    [InlineData("\"includeFrom\": [{ \"path\": \"\" }]", "includeFrom[0].path:")]
    public void Anything_else_is_an_error_that_says_where(string settings, string where)
        => Assert.StartsWith(where, Assert.Single(Parse(settings).Errors));

    [Fact]
    public void An_entry_of_a_file_has_keywords_and_nothing_else_of_it()
    {
        Assert.StartsWith("files[0].keywords[0].name:", Assert.Single(Parse("", ", \"keywords\": [{ \"name\": \"a/b\" }]").Errors));
        Assert.StartsWith("files[0].default:", Assert.Single(Parse("", ", \"default\": null").Errors));
        Assert.StartsWith("version:", Assert.Single(KeywordsParser.Parse("{}").Errors));
    }

    [Theory]
    [InlineData("@johndoe", true)]
    [InlineData("C#", false)]
    [InlineData("#x", false)]
    [InlineData("a$b", false)]
    [InlineData("john.doe", true)]
    [InlineData("_x~!&", true)]
    [InlineData("ü😀", true)]
    [InlineData("a b", false)]
    [InlineData("a\u200bb", false)]
    [InlineData("$x", false)]
    [InlineData("a:b", false)]
    [InlineData("a<b", false)]
    [InlineData("a/b", false)]
    [InlineData("a`b", false)]
    [InlineData("", false)]
    public void Names_have_rules(string name, bool isValid) => Assert.Equal(isValid, KeywordNames.IsValid(name));

    [Fact]
    public void There_is_a_most_of_everything()
    {
        string Many(int count) => string.Join(',', Enumerable.Range(0, count).Select(i => $"{{ \"name\": \"k{i}\" }}"));
        Assert.True(Parse($"\"keywords\": [{Many(1000)}]").IsValid);
        Assert.StartsWith("keywords:", Assert.Single(Parse($"\"keywords\": [{Many(1001)}]").Errors));
        Assert.True(KeywordNames.IsValid(new string('x', 255)));
        Assert.False(KeywordNames.IsValid(new string('x', 256)));
    }
}
