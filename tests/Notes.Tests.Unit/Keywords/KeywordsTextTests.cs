using Notes.Features.Configuration;
using Notes.Features.Keywords;

namespace Notes.Tests.Unit.Keywords;

/// <summary>What the app changes in the text of a <c>.keywords.json</c> by itself.</summary>
public sealed class KeywordsTextTests
{
    private const string Text = """
        {
            "version": "1.0.0",
            "default": { "namePrefix": "@" }, // mine
            "keywords": [{ "name": "own" }], // the "keywords": []
            "files": [ { "name": "b.md", "keywords": [{ "name": "b" }] } ]
        }
        """;

    [Fact]
    public void A_copy_keeps_everything_but_the_keywords()
    {
        Assert.Equal("""
            {
                "version": "1.0.0",
                "default": { "namePrefix": "@" }, // mine
                "keywords": [], // the "keywords": []
                "files": []
            }
            """, ConfigText.WithoutKeywords(Text));
        foreach (string nothing in new[] { "nothing", "[]", "{ \"version\": \"1.0.0\" }", "{ \"files\": [" })
            Assert.Equal(nothing, ConfigText.WithoutKeywords(nothing));
    }

    [Theory]
    [InlineData(Text)]
    [InlineData("{ \"version\": \"1.0.0\" }")]
    [InlineData("{\n    \"version\": \"1.0.0\",\n    \"files\": []\n}")]
    public void An_entry_gets_what_another_had_wherever_it_is_put(string text)
    {
        const string Written = "[\n    { \"name\": \"moved\" } // mine\n]";
        foreach (string? file in new[] { null, "new.md" })
        {
            string updated = ConfigText.SetKeywords(text, file, Written)!;

            ParseResult<DirectoryKeywords> parsed = KeywordsParser.Parse(updated);
            Assert.True(parsed.IsValid, parsed.ErrorText + "\n" + updated);
            Assert.Equal("moved", Assert.Single(parsed.Value!.Of(file)).Name);
            Assert.Contains("// mine", ConfigText.GetKeywords(updated, file));
        }
    }
}
