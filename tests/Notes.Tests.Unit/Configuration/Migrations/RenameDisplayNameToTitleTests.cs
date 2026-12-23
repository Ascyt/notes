using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration to 2.0.0, which renames the option <c>displayName</c> to <c>title</c>.</summary>
public sealed class RenameDisplayNameToTitleTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    // Everywhere the option can be, and a redirect and a file that are only called that
    private const string Old = """
        {
            "version": "1.8.0",
            "perms": { "inherit": true, "listedAllow": ["l"] },
            "gitignore": false,
            // mine
            "options": {
                "displayName": "Photos", // the "displayName"
                "redirects": { "displayName": { "to": "/x", "displayName": "X", "listed": true }, "b": "/displayName" }
            },
            "forcedOptions": { "displayName": null },
            "files": [ { "name": "displayName", "perms": { "inherit": true, "listedAllow": ["l"] }, "options": { "displayName": "Plan" } } ]
        }
        """;

    private static readonly string New = Old.Replace("\"version\": \"1.8.0\"", $"\"version\": \"{ConfigVersions.Current}\"")
        .Replace("\"displayName\": \"Photos\"", "\"title\": \"Photos\"").Replace("\"displayName\": \"X\"", "\"title\": \"X\"")
        .Replace("\"displayName\": null", "\"title\": null").Replace("\"displayName\": \"Plan\"", "\"title\": \"Plan\"");

    [Fact]
    public void It_is_renamed_in_every_block_and_redirect_and_nothing_else_changes()
    {
        MigrationResult result = Migrator.Migrate(Old);

        Assert.Null(result.Error);
        // (What later migrations add comes on top)
        Assert.Equal(ConfigText.AddNoKeywords(ConfigText.RemovePerms(New)!), result.Text);
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(result.Text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText);
    }

    [Fact]
    public void A_file_that_was_read_into_an_object_gets_the_same()
    {
        System.Text.Json.JsonDocumentOptions options = new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip };
        JsonObject root = JsonNode.Parse(Old, documentOptions: options)!.AsObject();

        new RenameDisplayNameToTitle().Apply(root);

        JsonObject expected = JsonNode.Parse(New, documentOptions: options)!.AsObject();
        expected["version"] = "1.8.0"; // (set by the migrator)
        Assert.Equal(expected.ToJsonString(), root.ToJsonString());
    }
}
