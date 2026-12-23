using Notes.Features.Configuration;

namespace Notes.Tests.Unit.Keywords;

/// <summary>What the app changes about the lists of keywords in the text of a configuration by itself.</summary>
public sealed class KeywordListsTextTests
{
    private const string Text = """
        {
            "keywords": [{ "name": "own" }], // the "keywords": []
            "files": [
                { "name": "a.md" },
                { "name": "b.md", "keywords": [{ "name": "b" }] },
                {
                    "name": "c.md", // ü
                    "options": { "keywords": 1 } // last
                }
            ]
        }
        """;

    private const string WithLists = """
        {
            "keywords": [{ "name": "own" }], // the "keywords": []
            "files": [
                { "name": "a.md", "keywords": [] },
                { "name": "b.md", "keywords": [{ "name": "b" }] },
                {
                    "name": "c.md", // ü
                    "options": { "keywords": 1 },
                    "keywords": [] // last
                }
            ]
        }
        """;

    private static string Lines(string text) => text.ReplaceLineEndings("\n");

    [Fact]
    public void Empty_lists_come_and_go_and_nothing_else_changes()
    {
        Assert.Equal(Lines(WithLists), ConfigText.SetEmptyKeywordLists(Lines(Text), true));
        Assert.Equal(Lines(WithLists), ConfigText.SetEmptyKeywordLists(Lines(WithLists), true));
        Assert.Equal(Lines(Text), ConfigText.SetEmptyKeywordLists(Lines(WithLists), false));
        Assert.Equal(Lines(Text), ConfigText.SetEmptyKeywordLists(Lines(Text), false));
    }

    [Theory]
    [InlineData("{ \"keywords\": [], \"name\": \"a\" }", "{ \"name\": \"a\" }")]
    [InlineData("{ \"name\": \"a\", \"keywords\": [ ], \"options\": {} }", "{ \"name\": \"a\", \"options\": {} }")]
    [InlineData("{ \"name\": \"a\", \"keywords\": [ /* later */ ] }", "{ \"name\": \"a\", \"keywords\": [ /* later */ ] }")]
    [InlineData("{ \"name\": \"a\", \"keywords\": null }", "{ \"name\": \"a\", \"keywords\": null }")]
    public void An_empty_list_goes_wherever_it_is(string entry, string expected)
        => Assert.Equal($"{{ \"files\": [{expected}] }}", ConfigText.SetEmptyKeywordLists($"{{ \"files\": [{entry}] }}", false));

    [Fact]
    public void Every_list_can_be_emptied()
        => Assert.Equal(Lines(Text).Replace("[{ \"name\": \"own\" }]", "[]").Replace("[{ \"name\": \"b\" }]", "[]"), ConfigText.WithoutKeywords(Lines(Text)));

    [Theory]
    [InlineData("nothing")]
    [InlineData("[]")]
    [InlineData("{ \"keywords\": [] }")]
    [InlineData("{ \"files\": [")]
    public void What_is_no_configuration_is_not_edited(string text)
    {
        Assert.Null(ConfigText.SetEmptyKeywordLists(text, true));
        Assert.Null(ConfigText.WithoutKeywords(text));
    }
}
