using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration to 2.5.0, which adds the settings of keywords with nothing set.</summary>
public sealed class AddNoKeywordsTests
{
    private const string Old = """
        {
            "version": "2.4.0",
            "gitignore": true, // mine
            // the files
            "files": [ { "name": "a.md" } ]
        }
        """;

    [Fact]
    public void They_are_added_with_a_comment_each_and_nothing_else_changes()
    {
        string text = new AddNoKeywords().ApplyToText(Old).ReplaceLineEndings("\n");

        foreach (string line in new[] { "    \"useKeywordsFrom\": null,", "    \"keywordDefault\": null,", "    \"keywords\": [],", "    \"gitignore\": true, // mine", "    // the files" })
            Assert.Contains("\n" + line, text);
        Assert.Equal(6, text.Split('\n').Count(line => line.StartsWith("    // ")) - 1);
    }

    /// <summary>2.6.0 takes them out again: with nothing set, nothing of them is left, and there is no file for them.</summary>
    [Fact]
    public void They_leave_nothing_behind()
    {
        MigrationResult result = new ConfigMigrator(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance).Migrate(Old);

        Assert.Null(result.Error);
        Assert.Empty(result.SplitOff);
        Assert.Equal(Old.Replace("2.4.0", Cfg.Version).ReplaceLineEndings("\n"), result.Text.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_file_that_was_read_into_an_object_gets_the_same()
    {
        JsonDocumentOptions options = new() { CommentHandling = JsonCommentHandling.Skip };
        JsonObject root = JsonNode.Parse(Old, documentOptions: options)!.AsObject();
        new AddNoKeywords().Apply(root);

        Assert.Equal(JsonNode.Parse(new AddNoKeywords().ApplyToText(Old), documentOptions: options)!.ToJsonString(), root.ToJsonString());
    }
}
