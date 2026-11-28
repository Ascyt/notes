using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;

namespace Notes.Tests.Unit;

/// <summary>The migration to 1.7.0, which adds <c>"listedAllow": ["l"]</c> to every perms block, applied by the app's own migrator.</summary>
public sealed class AddDefaultListedTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Parse(Cfg.Version), ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    private static readonly JsonDocumentOptions WithComments = new() { CommentHandling = JsonCommentHandling.Skip };

    private static FolderConfig Parsed(string text)
    {
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText);
        return parsed.Value!;
    }

    [Fact]
    public void Every_perms_block_gets_it_and_the_comments_stay()
    {
        const string old = """
                           {
                               "version": "1.6.0",
                               "perms": {
                                   "inherit": true,
                                   "rwAllow": ["g:team"] // the team
                               },
                               "gitignore": false,
                               "password": null,
                               "archive": { "enabled": false },
                               // the files
                               "files": [
                                   { "name": "a.md", "perms": { "inherit": true } },
                                   { "name": "b.md", "perms": { "inherit": false, "listedDeny": ["l"] } }
                               ]
                           }
                           """;

        MigrationResult result = Migrator.Migrate(old);

        Assert.Null(result.Error);
        Assert.Contains("\"rwAllow\": [\"g:team\"], // the team\n        \"listedAllow\": [\"l\"]\n    },", result.Text);
        Assert.Contains("// the files", result.Text);
        Assert.Contains("{ \"name\": \"a.md\", \"perms\": { \"inherit\": true, \"listedAllow\": [\"l\"] } }", result.Text);
        // One that says something about being listed already is left as it is
        Assert.Contains("{ \"inherit\": false, \"listedDeny\": [\"l\"] }", result.Text);
        FolderConfig config = Parsed(result.Text);
        Assert.Equal(["l"], config.Perms.ListedAllow);
        Assert.Equal(["l"], config.FindFile("a.md")!.Perms.ListedAllow);
        Assert.Empty(config.FindFile("b.md")!.Perms.ListedAllow);
    }

    [Fact]
    public void An_empty_block_and_windows_line_breaks_are_handled()
    {
        string? text = ConfigText.AddDefaultListed("{\r\n    \"perms\": {\r\n        \"inherit\": true\r\n    },\r\n    \"files\": [ { \"name\": \"a.md\", \"perms\": {} } ]\r\n}\r\n");

        Assert.NotNull(text);
        Assert.Contains("\"inherit\": true,\r\n        \"listedAllow\": [\"l\"]\r\n    },", text);
        Assert.Contains("\"perms\": { \"listedAllow\": [\"l\"] }", text);
        Assert.DoesNotMatch("[^\r]\n", text);
        _ = JsonNode.Parse(text, documentOptions: WithComments);
    }

    [Fact]
    public void The_object_version_makes_the_same_change()
    {
        JsonObject root = JsonNode.Parse("""{ "perms": { "inherit": true }, "files": [ { "name": "a.md", "perms": { "inherit": true, "listedDeny": ["a"] } } ] }""")!
            .AsObject();

        new AddDefaultListed().Apply(root);

        Assert.Equal("l", root["perms"]!["listedAllow"]![0]!.GetValue<string>());
        Assert.Null(root["files"]![0]!["perms"]!["listedAllow"]);
    }

    [Fact]
    public void The_default_configuration_and_new_file_entries_have_it_already()
    {
        string text = ConfigText.Default(["a.md"], ConfigVersions.Current);
        string? withFile = ConfigText.AddFile(text, "b.md");

        Assert.Equal(text, ConfigText.AddDefaultListed(text));
        Assert.NotNull(withFile);
        Assert.Equal(["l"], Parsed(withFile).FindFile("b.md")!.Perms.ListedAllow);
        Assert.Equal(["l"], Parsed(text).Perms.ListedAllow);
    }

    [Fact]
    public void A_principal_may_not_be_allowed_and_denied_being_listed()
    {
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(
            """{ "perms": { "inherit": true, "listedAllow": ["l"], "listedDeny": ["l"] }, "gitignore": false, "files": [] }""", existingFiles: null);

        Assert.False(parsed.IsValid);
    }
}
