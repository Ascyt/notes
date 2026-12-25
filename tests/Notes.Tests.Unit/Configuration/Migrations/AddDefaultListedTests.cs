using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.OwnFiles;
using Notes.Features.Permissions;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration to 1.7.0, which adds <c>"listedAllow": ["l"]</c> to every perms block, applied by the app's own
/// migrator (which moves them to the <c>.perms.json</c> after that).</summary>
public sealed class AddDefaultListedTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Parse(Cfg.Version), ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    private static readonly JsonDocumentOptions WithComments = new() { CommentHandling = JsonCommentHandling.Skip };

    private static FolderPerms Parsed(string text)
    {
        ParseResult<FolderPerms> parsed = PermsParser.ParseFolder(text, existingFiles: null);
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
        string perms = result.SplitOff[OwnFile.Permissions];
        Assert.Contains("\"rwAllow\": [\"g:team\"], // the team\n        \"listedAllow\": [\"l\"]\n    },", perms);
        Assert.Contains("{ \"name\": \"a.md\", \"perms\": { \"inherit\": true, \"listedAllow\": [\"l\"] } }", perms);
        // One that says something about being listed already is left as it is
        Assert.Contains("{ \"inherit\": false, \"listedDeny\": [\"l\"] }", perms);
        FolderPerms parsed = Parsed(perms);
        Assert.Equal(["l"], parsed.Perms.ListedAllow);
        Assert.Equal(["l"], parsed.FindFile("a.md")!.ListedAllow);
        Assert.Empty(parsed.FindFile("b.md")!.ListedAllow);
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
    public void The_default_permissions_and_new_file_entries_have_it_already()
    {
        string text = ConfigText.DefaultPerms(["a.md"], PermsVersions.Current);
        string? withFile = ConfigText.AddFilePerms(text, "b.md");

        Assert.Equal(text, ConfigText.AddDefaultListed(text));
        Assert.NotNull(withFile);
        Assert.Equal(["l"], Parsed(withFile).FindFile("b.md")!.ListedAllow);
        Assert.Equal(["l"], Parsed(text).Perms.ListedAllow);
    }

    [Fact]
    public void A_principal_may_not_be_allowed_and_denied_being_listed()
    {
        ParseResult<FolderPerms> parsed = PermsParser.ParseFolder(
            """{ "perms": { "inherit": true, "listedAllow": ["l"], "listedDeny": ["l"] }, "files": [] }""", existingFiles: null);

        Assert.False(parsed.IsValid);
    }
}
