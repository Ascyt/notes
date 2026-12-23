using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration to 2.4.0, which renames the option <c>newFolderName</c> to <c>newDirectoryName</c>.</summary>
public sealed class RenameNewFolderNameTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    // Everywhere the option can be, and a redirect and a file that are only called that
    private const string Old = """
        {
            "version": "2.3.0",
            "gitignore": false,
            // mine
            "options": {
                "newFolderName": "a {yyyy}", // the "newFolderName"
                "redirects": { "newFolderName": "/x" }
            },
            "forcedOptions": { "newFolderName": "b {yyyy}" },
            "files": [ { "name": "newFolderName", "options": { "pinned": true } } ]
        }
        """;

    private static readonly string New = Old.Replace("\"version\": \"2.3.0\"", $"\"version\": \"{ConfigVersions.Current}\"")
        .Replace("\"newFolderName\": \"a", "\"newDirectoryName\": \"a").Replace("\"newFolderName\": \"b", "\"newDirectoryName\": \"b");

    [Fact]
    public void It_is_renamed_in_every_block_and_nothing_else_changes()
    {
        MigrationResult result = Migrator.Migrate(Old);

        Assert.Null(result.Error);
        // (What the next migration adds comes on top)
        Assert.Equal(ConfigText.AddNoKeywords(New), result.Text);
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(result.Text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText);
    }

    [Fact]
    public void A_file_that_was_read_into_an_object_gets_the_same()
    {
        JsonDocumentOptions options = new() { CommentHandling = JsonCommentHandling.Skip };
        JsonObject root = JsonNode.Parse(Old, documentOptions: options)!.AsObject();

        new RenameNewFolderName().Apply(root);

        JsonObject expected = JsonNode.Parse(New, documentOptions: options)!.AsObject();
        expected["version"] = "2.3.0"; // (set by the migrator)
        Assert.Equal(expected.ToJsonString(), root.ToJsonString());
    }
}
