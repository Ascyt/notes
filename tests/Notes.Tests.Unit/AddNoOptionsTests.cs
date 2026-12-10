using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Preferences.Options;

namespace Notes.Tests.Unit;

/// <summary>
/// The migration to 1.8.0, which adds <c>"options": {}</c> and <c>"forcedOptions": {}</c> with their comments, and the options of a
/// configuration as the parser reads them.
/// </summary>
public sealed class AddNoOptionsTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Parse(Cfg.Version), ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    private static FolderConfig Parsed(string text)
    {
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText);
        return parsed.Value!;
    }

    private static List<string> Keys(string text)
        => [.. JsonNode.Parse(text, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!.AsObject()
            .Select(property => property.Key)];

    [Fact]
    public void A_file_of_1_7_0_keeps_its_comments_and_gets_both_with_their_comments_before_files()
    {
        const string old = """
                           {
                               // mine
                               "version": "1.7.0",
                               "perms": { "inherit": true, "listedAllow": ["l"] },
                               "gitignore": false,
                               "password": null,
                               "archive": { "enabled": false }, // not zipped
                               // the files
                               "files": []
                           }
                           """;

        MigrationResult result = Migrator.Migrate(old);

        Assert.Null(result.Error);
        Assert.Contains("// mine", result.Text);
        Assert.Contains("\"archive\": { \"enabled\": false }, // not zipped\n", result.Text);
        Assert.Matches(@"// not zipped\n(    //[^\n]*\n)+    ""options"": \{\},\n(    //[^\n]*\n)+    ""forcedOptions"": \{\},\n    // the files\n",
            result.Text);
        Assert.Equal(["version", "perms", "gitignore", "password", "archive", "options", "forcedOptions", "files"], Keys(result.Text));
        FolderConfig config = Parsed(result.Text);
        Assert.True(config.Options.IsEmpty);
        Assert.True(config.ForcedOptions.IsEmpty);
    }

    [Fact]
    public void Options_that_are_there_stay_and_only_the_missing_one_is_added()
    {
        const string old = """{ "version": "1.7.0", "perms": { "inherit": true }, "gitignore": false, "options": { "pinned": true }, "files": [] }""";

        MigrationResult result = Migrator.Migrate(old);

        Assert.Null(result.Error);
        Assert.Single(Keys(result.Text), key => key == "options");
        Assert.True(Parsed(result.Text).Options.TryGet(OptionSettings.Pinned, out _));
        Assert.Contains("forcedOptions", Keys(result.Text));
    }

    [Fact]
    public void A_new_configuration_has_both_empty_and_says_where_to_see_them()
    {
        string text = ConfigText.Default(["a.md"], ConfigVersions.Current);

        Assert.Matches(@"(    //[^\n]*Alt\+P[^\n]*\n)    ""options"": \{\},\n", text);
        Assert.True(Parsed(text).Options.IsEmpty);
        Assert.True(ConfigParser.ParseFileBody(ConfigText.DefaultFileBody()).IsValid);
    }

    [Fact]
    public void The_folder_and_each_file_have_options_and_forced_options()
    {
        FolderConfig config = Parsed($$"""
            {
              "version": "{{Cfg.Version}}", "perms": { "inherit": true }, "gitignore": false,
              "options": { "ordering": { "by": "modified" }, "redirects": { "cats": "/catPictures" } },
              "forcedOptions": { "lock": "readonly" },
              "files": [ { "name": "plan.md", "perms": { "inherit": true }, "options": { "pinned": true }, "forcedOptions": { "lock": null } } ]
            }
            """);

        Assert.Equal("modified", config.Options.Settings[OptionSettings.OrderingBy]!.GetValue<string>());
        Assert.Equal("/catPictures", config.Options.Redirects["cats"]!.To);
        Assert.Equal("readonly", config.ForcedOptions.Settings[OptionSettings.Lock]!.GetValue<string>());
        FileEntry plan = config.FindFile("plan.md")!;
        Assert.True(plan.Options.Settings[OptionSettings.Pinned]!.GetValue<bool>());
        Assert.True(plan.ForcedOptions.TryGet(OptionSettings.Lock, out JsonNode? unlocked) && unlocked is null);
    }

    [Theory]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "options": { "lock": "frozen" }, "files": [] }""", "options.lock")]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "forcedOptions": [], "files": [] }""", "forcedOptions")]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "files": [ { "name": "a.md", "perms": { "inherit": true }, "options": { "redirects": {} } } ] }""",
        "files[0].options.redirects")]
    public void Invalid_options_make_the_configuration_invalid_and_say_where(string text, string where)
    {
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, existingFiles: null);

        Assert.False(parsed.IsValid);
        Assert.Contains(parsed.Errors, error => error.StartsWith(where + ":"));
    }
}
