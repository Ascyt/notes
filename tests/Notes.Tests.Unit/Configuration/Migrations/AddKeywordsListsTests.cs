using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.OwnFiles;
using Notes.Features.Permissions;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration of the <c>.perms.json</c> to 1.1.0, which copies the <c>config</c> lists to the <c>keywords</c> lists.</summary>
public sealed class AddKeywordsListsTests
{
    private static readonly PermsMigrator Migrator = new(NullLogger<ConfigMigrator>.Instance);

    private const string Old = """
        {
            "version": "1.0.0",
            // listedAllow, listedDeny (shown in the listing of the folder above; its address works either way for whoever may read it),
            // configAllow, configReadonly, configDeny (edit or see the configuration, .config.json; nobody else may, also without configDeny).
            // mine
            "perms": {
                "inherit": true,
                "configAllow": ["u:alice"], // alice
                "rwAllow": ["g:team"],
                "configReadonly": [
                    "g:team",
                    "u:bob"
                ] // the team
            },
            "files": [
                { "name": "a.md", "perms": { "inherit": true, "configDeny": [ "l" ] } }, // a's
                { "name": "b.md", "perms": { "inherit": true, "listedAllow": ["l"] } }
            ]
        }
        """;

    private const string New = """
        {
            "version": "1.1.0",
            // listedAllow, listedDeny (shown in the listing of the folder above; its address works either way for whoever may read it),
            // configAllow, configReadonly, configDeny (edit or see the configuration, .config.json; nobody else may, also without configDeny).
            // keywordsAllow, keywordsReadonly, keywordsDeny (the same for the keywords, .keywords.json).
            // mine
            "perms": {
                "inherit": true,
                "configAllow": ["u:alice"], // alice
                "rwAllow": ["g:team"],
                "configReadonly": [
                    "g:team",
                    "u:bob"
                ], // the team
                "keywordsAllow": ["u:alice"],
                "keywordsReadonly": [
                    "g:team",
                    "u:bob"
                ]
            },
            "files": [
                { "name": "a.md", "perms": { "inherit": true, "configDeny": [ "l" ], "keywordsDeny": [ "l" ] } }, // a's
                { "name": "b.md", "perms": { "inherit": true, "listedAllow": ["l"] } }
            ]
        }
        """;

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Every_block_gets_its_own_lists_and_nothing_else_changes(string lineBreak)
    {
        MigrationResult result = Migrator.Migrate(Old.ReplaceLineEndings(lineBreak));

        Assert.Null(result.Error);
        Assert.Equal(New.ReplaceLineEndings(lineBreak), result.Text);
        Assert.True(PermsParser.ParseFolder(result.Text, existingFiles: null).IsValid);
    }

    [Fact]
    public void The_object_version_makes_the_same_change()
    {
        JsonDocumentOptions options = new() { CommentHandling = JsonCommentHandling.Skip };
        JsonObject root = JsonNode.Parse(Old, documentOptions: options)!.AsObject();

        new AddKeywordsLists().Apply(root);

        Assert.Equal(JsonNode.Parse(ConfigText.AddKeywordsLists(Old)!, documentOptions: options)!.ToJsonString(), root.ToJsonString());
    }

    /// <summary>The folder was closed by it, and must not be opened by the update.</summary>
    [Theory]
    [InlineData("""{ "version": "1.0.0", "perms": { "inherit": true, "configAllow": ["a"] }, "files": [] }""")]
    [InlineData("""{ "version": "1.0.0", "perms": { "inherit": true, "configAllow": "l" }, "files": [] }""")]
    [InlineData("""{ "version": "1.0.0", "perms": { "inherit": true, "configAllow": ["l"], "configAllow": [] }, "files": [] }""")]
    [InlineData("""{ "version": "1.0.0", "perms": { "inherit": true, "configAllow": ["l"], "configDeny": ["l"] }, "files": [] }""")]
    [InlineData("""{ "version": "1.0.0", "perms": 1, "files": [] }""")]
    [InlineData("""{ "version": "1.0.0", "perms": { "configAllow": ["l"] }, "files": [ 1, { "perms": null } ] }""")]
    public void What_was_not_valid_stays_so(string old)
    {
        MigrationResult result = Migrator.Migrate(old);

        Assert.True(result.Error is not null || !PermsParser.ParseFolder(result.Text, existingFiles: null).IsValid);
    }

    [Fact]
    public void New_permissions_need_nothing_of_it()
    {
        string text = ConfigText.DefaultPerms(["a.md"], PermsVersions.Current);

        Assert.Equal(text, ConfigText.AddKeywordsLists(text));
    }

    /// <summary>A configuration from before the permissions had a file goes through both, one after the other.</summary>
    [Fact]
    public void Permissions_out_of_an_old_configuration_have_the_comment_once()
    {
        MigrationResult config = new ConfigMigrator(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance)
            .Migrate("""{ "version": "2.2.0", "perms": { "inherit": true, "listedAllow": ["l"] }, "gitignore": false, "files": [] }""");

        MigrationResult perms = Migrator.Migrate(config.SplitOff[OwnFile.Permissions]);

        Assert.Equal(2, perms.Text.Split("keywordsAllow").Length);
        Assert.True(PermsParser.ParseFolder(perms.Text, existingFiles: null).IsValid);
    }
}
