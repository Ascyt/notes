using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Keywords.Editing;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Keywords;

/// <summary>The parts of a <c>.keywords.json</c> as the dialog edits them: how they are taken out of its text and put back, and checked.</summary>
public sealed class KeywordsPartsTests
{
    // (However git checked this file out)
    private static readonly string Text = """
        {
            "version": "1.0.0",
            // mine
            "keywords": [
                { "name": "team" }, // us

                { "name": "crew" }
            ], // after
            "default": null,
            "includeFrom": [],
            "files": [
                { "name": "a.md", "keywords": [{ "name": "a" }] }, // a's
                {
                    "name": "b.md",
                    "keywords": [
                        { "name": "b" }
                    ]
                }
            ]
        }
        """.ReplaceLineEndings("\n");

    private static readonly KeywordsPartChecks Checks = new(new Config
    {
        Dir = "notes", Auth = new AuthConfig { Authority = "https://auth.invalid", ClientId = "c", ClientSecret = "s" }
    }, new ConfigTexts(), new KeywordsDialogTexts());

    [Fact]
    public void A_part_is_shown_as_it_is_written_and_empty_where_nothing_is_set()
    {
        Assert.Equal("[\n    { \"name\": \"team\" }, // us\n\n    { \"name\": \"crew\" }\n]", ConfigText.GetKeywordsPart(Text, null, "keywords"));
        Assert.Equal("[\n    { \"name\": \"b\" }\n]", ConfigText.GetKeywordsPart(Text, "b.md", "keywords"));
        Assert.Equal("", ConfigText.GetKeywordsPart(Text, null, "default"));
        // (No keywords at all, which is something else than what the directory above says)
        Assert.Equal("[]", ConfigText.GetKeywordsPart(Text, null, "includeFrom"));
        Assert.Equal("", ConfigText.GetKeywordsPart(Text, "other.md", "keywords"));
        foreach (string key in new[] { "keywords", "default", "includeFrom" })
            Assert.Equal("", ConfigText.GetKeywordsPart(ConfigText.DefaultKeywords(KeywordsVersions.Current), null, key));
    }

    [Theory]
    [InlineData(null, "keywords")]
    [InlineData(null, "includeFrom")]
    [InlineData("a.md", "keywords")]
    [InlineData("b.md", "keywords")]
    public void A_part_put_back_as_it_was_shown_changes_nothing(string? file, string key)
        => Assert.Equal(Text, ConfigText.SetKeywordsPart(Text, file, key, ConfigText.GetKeywordsPart(Text, file, key)));

    [Fact]
    public void Only_the_part_changes()
    {
        Assert.Equal(Text.Replace("\"default\": null", "\"default\": {\n        \"namePrefix\": \"@\"\n    }"),
            ConfigText.SetKeywordsPart(Text, null, "default", "{\n    \"namePrefix\": \"@\"\n}"));
        Assert.Equal(Text.Replace("[{ \"name\": \"a\" }]", "[{ \"name\": \"z\" }]"), ConfigText.SetKeywordsPart(Text, "a.md", "keywords", "[{ \"name\": \"z\" }]"));
        Assert.Equal(Text.Replace("\"includeFrom\": []", "\"includeFrom\": null"), ConfigText.SetKeywordsPart(Text, null, "includeFrom", ""));

        string without = ConfigText.SetKeywordsPart(Text, "a.md", "keywords", "")!;
        Assert.DoesNotContain("a.md", without);
        Assert.Contains("// a's", without);
        Assert.True(KeywordsParser.Parse(without).IsValid);
        Assert.Equal(Text, ConfigText.SetKeywordsPart(Text, "none.md", "keywords", ""));

        string added = ConfigText.SetKeywordsPart(Text, "new.md", "keywords", "[\n    { \"name\": \"n\" }\n]")!;
        Assert.Equal("[\n    { \"name\": \"n\" }\n]", ConfigText.GetKeywordsPart(added, "new.md", "keywords"));
        Assert.True(KeywordsParser.Parse(added).IsValid);
    }

    [Theory]
    [InlineData("keywords", "")]
    [InlineData("keywords", " \n ")]
    [InlineData("keywords", "[ /* none yet */ ]")]
    [InlineData("keywords", "[{ \"name\": \"a\" } // one\n]")]
    [InlineData("default", "{ \"namePrefix\": \"@\", \"title\": null }")]
    [InlineData("default", "null")]
    [InlineData("includeFrom", "[{ \"path\": \".\" }]")]
    public void A_part_that_is_right_can_be_saved(string key, string text) => Assert.True(Checks.Read(key, text).IsValid);

    [Theory]
    [InlineData("keywords", "[", "Not valid JSON")]
    [InlineData("keywords", "null", "keywords")]
    [InlineData("keywords", "[{ \"name\": \"a b\" }]", "keywords[0].name")]
    [InlineData("keywords", "[{ \"name\": \"a\" }] // one", "comment")]
    [InlineData("keywords", "/* one */ [{ \"name\": \"a\" }]", "comment")]
    [InlineData("default", "null // none", "comment")]
    [InlineData("default", "{ \"prefix\": \"@\" }", "default")]
    [InlineData("includeFrom", "[{ \"path\": \"\" }]", "includeFrom[0].path")]
    // Nothing gets into the file that is more than the part
    [InlineData("keywords", "[], \"files\": []", "Not valid JSON")]
    [InlineData("default", "{} }", "Not valid JSON")]
    public void One_that_is_not_says_why(string key, string text, string expected)
        => Assert.Contains(expected, Checks.Read(key, text).ErrorText, StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void What_applies_is_written_as_a_directory_would_set_it()
    {
        Assert.Equal("", AppliedDefaultText.Of(new KeywordDefault(false, "", new KeywordStyle())));

        string text = AppliedDefaultText.Of(new KeywordDefault(false, "@", new KeywordStyle
        {
            Type = ReferenceType.Link, Title = new(null), IncludeWhitespace = false, RequireExplicitTag = true, EditorColor = new KeywordColor(0x0A0B0C),
            PreviewColor = new(new KeywordColor(0xC2185B))
        }));

        Assert.Contains("\"title\": null", text);
        KeywordDefault read = Checks.Read("default", text).Value!.Default!;
        Assert.Equal("@", read.NamePrefix);
        Assert.Equal(new KeywordStyle
        {
            Type = ReferenceType.Link, Title = new(null), IncludeWhitespace = false, RequireExplicitTag = true, EditorColor = new KeywordColor(0x0A0B0C),
            PreviewColor = new(new KeywordColor(0xC2185B))
        }, read.Style);
    }
}
