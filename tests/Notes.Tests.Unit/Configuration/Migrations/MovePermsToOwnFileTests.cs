using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;
using Notes.Features.OwnFiles;
using Notes.Features.Permissions;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration to 2.3.0, which moves the permissions from the <c>.config.json</c> into a <c>.perms.json</c>.</summary>
public sealed class MovePermsToOwnFileTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    private static readonly FolderSettingsReader Reader = new(Migrator, new PermsMigrator(NullLogger<ConfigMigrator>.Instance), new KeywordsMigrator(NullLogger<ConfigMigrator>.Instance));

    private const string Old = """
        {
            "version": "2.2.0",
            // Who may do what in this folder. Subfolders and files start from these permissions.
            // Lists: rwAllow, rwReadOnly, rwDeny (see and change what is in it), cdAllow, cdCreateOnly, cdDeny (create and delete),
            // ask bob before changing this
            "perms": {
                "inherit": false, // on purpose
                "rwAllow": ["g:team"]
            },
            // mine
            "gitignore": true,
            "passwordHash": "$2a$12$abcdefghijklmnopqrstuuJ0zTGEo3tYJt9vqmWGkWKdKTiJXmEXm",
            // The files of this folder, kept up to date automatically. A file with "inherit": true and no other lists has the
            // permissions of the folder; each is listed by its own listedAllow.
            "files": [
                { "name": "a.md", "perms": { "inherit": true, "listedAllow": ["l"] } }, // a's
                {
                    "name": "b.md",
                    "perms": {
                        "inherit": false // b only
                    },
                    "options": { "pinned": true }
                }
            ]
        }
        """;

    [Fact]
    public void Both_files_say_together_what_the_old_one_said()
    {
        FolderConfigState state = Reader.Read(Old, permsText: null);

        Assert.False(state.IsClosed, string.Join('\n', state.Errors.Concat(state.PermsErrors)));
        Assert.True(state.Config!.Gitignore);
        Assert.NotNull(state.Config.PasswordHash);
        Assert.False(state.Config.FindFile("b.md")!.Options.IsEmpty);
        Assert.False(state.Perms!.Perms.Inherit);
        Assert.Equal(["g:team"], state.Perms.Perms.RwAllow);
        Assert.True(state.Perms.FindFile("a.md")!.Inherit);
        Assert.False(state.Perms.FindFile("b.md")!.Inherit);
    }

    [Fact]
    public void The_comments_go_with_what_they_are_about()
    {
        MigrationResult result = Migrator.Migrate(Old);

        Assert.DoesNotContain("perm", result.Text);
        foreach (string kept in new[] { "// mine", "// a's", "// The files of this folder" })
            Assert.Contains(kept, result.Text);
        foreach (string moved in new[] { "// ask bob before changing this", "// on purpose", "// b only" })
        {
            Assert.DoesNotContain(moved, result.Text);
            Assert.Contains(moved, result.SplitOff.GetValueOrDefault(OwnFile.Permissions));
        }
        // The app's own comment is there once, as the current version has it
        Assert.Equal(2, result.SplitOff[OwnFile.Permissions].Split("// Who may do what").Length);
        Assert.Contains("configAllow", result.SplitOff.GetValueOrDefault(OwnFile.Permissions));
        Assert.DoesNotContain("passwordHash", result.SplitOff.GetValueOrDefault(OwnFile.Permissions));
    }

    [Fact]
    public void Windows_line_breaks_stay_in_the_configuration()
    {
        MigrationResult result = Migrator.Migrate(Old.ReplaceLineEndings("\r\n"));

        Assert.DoesNotMatch("[^\r]\n", result.Text);
        Assert.False(Reader.Read(Old.ReplaceLineEndings("\r\n"), null).IsClosed);
    }

    /// <summary>The folder was closed by it, and must not be opened by the update.</summary>
    [Theory]
    [InlineData("""{ "version": "2.2.0", "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true, "rwDeny": ["bob"] }, "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": false }, "perms": { "inherit": true }, "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": null, "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }, "gitignore": false, "files": [ { "name": "a.md" } ] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }, "gitignore": false, "files": [ { "name": "a.md", "perms": 1 } ] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }, "gitignore": false, "files": [ 1 ] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }, "gitignore": false, "files": {} }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }, "gitignore": false }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }, "gitignore": false, "x": 1, "files": [] }""")]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true }""")]
    public void What_was_not_valid_stays_so(string old)
    {
        // (Also with permissions next to it that would open the folder)
        Assert.True(Reader.Read(old, null).IsClosed);
        Assert.True(Reader.Read(old, Cfg.PermsText(Cfg.Perms())).IsClosed);

        MigrationResult result = Migrator.Migrate(old);
        Assert.True(Reader.Read(result.Text, result.SplitOff.GetValueOrDefault(OwnFile.Permissions)).IsClosed);
    }

    [Theory]
    [InlineData("""{ "version": "2.2.0", "perms": { "inherit": true } /* one */, "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.2.0", "gitignore": false, "files": [ { "name": "a.md", "perms": { "inherit": true } } ], "perms": { "inherit": true } }""")]
    [InlineData("{ \"version\": \"2.2.0\", \"perms\": { \"inherit\": true } // x, y\n , \"gitignore\": false, \"files\": [ { \"perms\": { \"inherit\": true } // z,\n , \"name\": \"a.md\" } ] }")]
    public void Any_layout_is_taken_apart(string old)
    {
        FolderConfigState state = Reader.Read(old, null);

        Assert.False(state.IsClosed, string.Join('\n', state.Errors.Concat(state.PermsErrors)) + "\n" + Migrator.Migrate(old).Text);
    }

    [Fact]
    public void The_object_version_makes_the_same_change()
    {
        JsonDocumentOptions options = new() { CommentHandling = JsonCommentHandling.Skip };
        JsonObject root = JsonNode.Parse(Old, documentOptions: options)!.AsObject();

        new MovePermsToOwnFile().Apply(root);

        Assert.Equal(JsonNode.Parse(ConfigText.RemovePerms(Old)!, documentOptions: options)!.ToJsonString(), root.ToJsonString());
    }

    [Fact]
    public void Permissions_in_a_current_configuration_close_the_folder()
        => Assert.True(Reader.Read($$"""{ "version": "{{Cfg.Version}}", "perms": { "inherit": true }, "gitignore": false, "files": [] }""", null).IsClosed);

    [Fact]
    public void Either_file_alone_is_enough_and_either_closes_the_folder()
    {
        string config = ConfigText.Default([], ConfigVersions.Current);
        string perms = ConfigText.DefaultPerms([], PermsVersions.Current);

        Assert.Null(Reader.Read(config, null).Perms);
        Assert.False(Reader.Read(config, null).IsClosed);
        Assert.False(Reader.Read(null, perms).IsClosed);
        Assert.True(Reader.Read("{", perms).IsClosed);
        Assert.True(Reader.Read(config, "{").IsClosed);
    }
}
