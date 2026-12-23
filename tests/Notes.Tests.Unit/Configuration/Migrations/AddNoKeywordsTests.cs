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
        MigrationResult result = new ConfigMigrator(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance).Migrate(Old);

        Assert.Null(result.Error);
        foreach (string line in new[] { "    \"useKeywordsFrom\": null,", "    \"keywordDefault\": null,", "    \"keywords\": [],", "    \"gitignore\": true, // mine", "    // the files" })
            Assert.Contains("\n" + line, result.Text.ReplaceLineEndings("\n"));
        // As a new configuration has them, comments included
        string[] added = [.. result.Text.ReplaceLineEndings("\n").Split('\n').Except(Old.ReplaceLineEndings("\n").Split('\n')).Where(line => !line.Contains("version"))];
        Assert.Contains(string.Join('\n', added), ConfigText.Default([], ConfigVersions.Current));
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(result.Text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText);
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
