using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Keywords;

/// <summary>How the settings of keywords are read from a configuration (docs/administration/keywords.md).</summary>
public sealed class KeywordsParserTests
{
    private static ParseResult<FolderConfig> Parse(string settings, string file = "")
        => ConfigParser.ParseFolder($$"""{ "version": "{{Cfg.Version}}", "gitignore": false, {{(settings == "" ? "" : settings + ",")}} "files": [{ "name": "a.md"{{file}} }] }""", null);

    [Fact]
    public void Everything_is_optional()
    {
        foreach (string settings in new[] { "", "\"useKeywordsFrom\": null, \"keywordDefault\": null, \"keywords\": []" })
        {
            FolderConfig config = Parse(settings).Value!;
            Assert.Null(config.Keywords.UseFrom);
            Assert.Null(config.Keywords.Default);
            Assert.Empty(config.Keywords.Own);
            Assert.Empty(config.FindFile("a.md")!.Keywords);
        }
    }

    [Fact]
    public void Everything_that_is_written_is_read()
    {
        FolderConfig config = Parse("""
            "useKeywordsFrom": [{ "path": "." }, { "path": "/people", "recursive": true }],
            "keywordDefault": { "recursive": true, "namePrefix": "@", "type": "link", "previewColor": null },
            "keywords": [{ "name": "team", "inherit": false, "type": "inplace", "title": "The team", "includeWhitespace": false,
                "requireExplicitTag": true, "editorColor": "#1a7F37", "previewColor": "#000001" }]
            """, ", \"keywords\": [{ \"name\": \"C#\" }, { \"name\": \"x\", \"title\": null }]").Value!;

        Assert.Equal([new KeywordSource(".", false), new KeywordSource("/people", true)], config.Keywords.UseFrom);
        Assert.Equal(new KeywordDefault(true, "@", new KeywordStyle { Type = ReferenceType.Link, PreviewColor = new Written<KeywordColor?>(null) }), config.Keywords.Default);
        Assert.Equal(new Keyword("team", false, new KeywordStyle
        {
            Type = ReferenceType.Inplace, Title = new Written<string?>("The team"), IncludeWhitespace = false, RequireExplicitTag = true,
            EditorColor = new KeywordColor(0x1a7f37), PreviewColor = new Written<KeywordColor?>(new KeywordColor(1))
        }), Assert.Single(config.Keywords.Own));
        Assert.Equal([new Keyword("C#", true, new KeywordStyle()), new Keyword("x", true, new KeywordStyle { Title = new Written<string?>(null) })],
            config.FindFile("a.md")!.Keywords);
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
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"editorColor\": \"red\" }]", "keywords[0].editorColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"editorColor\": null }]", "keywords[0].editorColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"previewColor\": \"#12345g\" }]", "keywords[0].previewColor:")]
    [InlineData("\"keywords\": [{ \"name\": \"x\", \"inherit\": 1 }]", "keywords[0].inherit:")]
    [InlineData("\"keywordDefault\": { \"namePrefix\": \"a b\" }", "keywordDefault.namePrefix:")]
    [InlineData("\"keywordDefault\": { \"name\": \"x\" }", "keywordDefault.name:")]
    [InlineData("\"useKeywordsFrom\": [{ \"recursive\": true }]", "useKeywordsFrom[0].path:")]
    [InlineData("\"useKeywordsFrom\": [{ \"path\": \"/a/../b\" }]", "useKeywordsFrom[0].path:")]
    [InlineData("\"useKeywordsFrom\": [{ \"path\": \"a//b\" }]", "useKeywordsFrom[0].path:")]
    [InlineData("\"useKeywordsFrom\": [{ \"path\": \"\" }]", "useKeywordsFrom[0].path:")]
    public void Anything_else_is_an_error_that_says_where(string settings, string where)
        => Assert.StartsWith(where, Assert.Single(Parse(settings).Errors));

    [Fact]
    public void An_entry_of_a_file_has_keywords_and_nothing_else_of_it()
    {
        Assert.StartsWith("files[0].keywords[0].name:", Assert.Single(Parse("", ", \"keywords\": [{ \"name\": \"a/b\" }]").Errors));
        Assert.StartsWith("files[0].keywordDefault:", Assert.Single(Parse("", ", \"keywordDefault\": null").Errors));
        Assert.True(ConfigParser.ParseFileBody("{ \"keywords\": [{ \"name\": \"x\" }] }").IsValid);
    }

    [Theory]
    [InlineData("@johndoe", true)]
    [InlineData("C#", true)]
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
