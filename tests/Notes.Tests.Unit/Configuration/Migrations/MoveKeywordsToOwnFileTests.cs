using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;
using Notes.Features.OwnFiles;

namespace Notes.Tests.Unit.Configuration.Migrations;

/// <summary>The migration to 2.6.0, which moves the keywords from the <c>.config.json</c> into a <c>.keywords.json</c>.</summary>
public sealed class MoveKeywordsToOwnFileTests
{
    private static readonly ConfigMigrator Migrator = new(ConfigVersions.Current, ConfigMigrations.All, NullLogger<ConfigMigrator>.Instance);

    private static readonly FolderSettingsReader Reader = new(Migrator, new PermsMigrator(NullLogger<ConfigMigrator>.Instance),
        new KeywordsMigrator(NullLogger<ConfigMigrator>.Instance));

    private const string Old = """
        {
            "version": "2.5.0",
            "gitignore": true, // mine
            // Whose keywords the files here and below can use: [{ "path": "/people", "recursive": true }]. null is as the folder above says;
            // where none says anything, files can use the keywords of their own folder.
            // (ask bob)
            "useKeywordsFrom": [
                { "path": "/people" } // all of them
            ],
            // What the keywords of what is in this folder have in common, such as { "namePrefix": "@", "type": "link" }.
            "keywordDefault": null,
            // Names that Markdown files can mention this folder by: [{ "name": "@team" }].
            // Next to its name, each can have: inherit, type ("default", "link", "inplace"), title, includeWhitespace, requireExplicitTag, color, editorColor, previewColor.
            // The entry of a file can have "keywords" too.
            "keywords": [{ "name": "docs" }],
            // the files
            "files": [
                { "name": "a.md", "keywords": [] }, // a's
                { "name": "b.md", "options": { "pinned": true }, "keywords": [{ "name": "b" }] },
                {
                    "name": "c.md",
                    "keywords": [
                        { "name": "c" } // c only
                    ]
                }
            ]
        }
        """;

    private static string Lines(string text) => text.ReplaceLineEndings("\n");

    [Fact]
    public void Both_files_are_as_if_they_had_been_written_so()
    {
        MigrationResult result = Migrator.Migrate(Lines(Old));

        Assert.Null(result.Error);
        Assert.Equal(Lines($$"""
            {
                "version": "{{Cfg.Version}}",
                "gitignore": true, // mine
                // the files
                "files": [
                    { "name": "a.md" }, // a's
                    { "name": "b.md", "options": { "pinned": true } },
                    {
                        "name": "c.md"
                    }
                ]
            }
            """), result.Text);
        Assert.Equal(Lines("""
            {
                // The version of this file's format. Kept up to date automatically: don't change it.
                "version": "1.0.0",
                // Whose keywords the files here and below can use: [{ "path": "/people", "recursive": true }]. null is as the folder above says;
                // where none says anything, files can use the keywords of their own folder.
                // (ask bob)
                "includeFrom": [
                    { "path": "/people" } // all of them
                ],
                // What the keywords of what is in this folder have in common, such as { "namePrefix": "@", "type": "link" }.
                "default": null,
                // Names that Markdown files can mention this folder by: [{ "name": "@team" }].
                // Next to its name, each can have: inherit, type ("default", "link", "inplace"), title, includeWhitespace, requireExplicitTag, color, editorColor, previewColor.
                "keywords": [{ "name": "docs" }],
                // The keywords of the files in this folder. Only those that have some are here.
                "files": [
                    { "name": "b.md", "keywords": [{ "name": "b" }] },
                    {
                        "name": "c.md",
                        "keywords": [
                            { "name": "c" } // c only
                        ]
                    }
                ]
            }

            """), result.SplitOff[OwnFile.Keywords]);
    }

    [Fact]
    public void An_old_configuration_counts_in_place_of_the_keywords_next_to_it()
    {
        FolderConfigState state = Reader.Read(Old, permsText: null, Cfg.Keywords("\"keywords\": [{ \"name\": \"other\" }]"));

        Assert.False(state.IsClosed, string.Join('\n', state.Errors));
        Assert.Empty(state.KeywordsErrors);
        Assert.Equal([new KeywordSource("/people", false)], state.Keywords.IncludeFrom);
        Assert.Equal(["docs", "b", "c"], [state.Keywords.Own[0].Name, state.Keywords.Of("B.md")[0].Name, state.Keywords.Of("c.md")[0].Name]);

        // One that sets nothing about them doesn't
        state = Reader.Read("""{ "version": "2.5.0", "gitignore": false, "useKeywordsFrom": null, "keywordDefault": null, "keywords": [], "files": [{ "name": "a.md", "keywords": [] }] }""",
            null, Cfg.Keywords("\"keywords\": [{ \"name\": \"other\" }]"));
        Assert.Equal("other", state.Keywords.Own[0].Name);
    }

    [Theory]
    [InlineData("""{ "version": "2.5.0", "keywords": 1, "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.5.0", "keywords": [{ "name": "x" }], "keywords": [], "gitignore": false, "files": [{ "name": "a.md", "keywords": [{ "name": "/" }] }] }""")]
    [InlineData("""{ "version": "2.5.0", "keywordDefault": { "x": 1 }, "gitignore": false, "files": [] }""")]
    public void What_was_not_valid_sets_nothing_but_closes_nothing_any_more(string old)
    {
        FolderConfigState state = Reader.Read(old, null);

        Assert.False(state.IsClosed, string.Join('\n', state.Errors));
        Assert.NotEmpty(state.KeywordsErrors);
        Assert.False(state.Keywords.SaySomething);
    }

    [Theory]
    [InlineData("""{ "version": "2.5.0", "keywords": [{ "name": "x" }] /* one */, "gitignore": false, "files": [] }""")]
    [InlineData("""{ "version": "2.5.0", "gitignore": false, "files": [], "keywords": [{ "name": "x" }] }""")]
    [InlineData("{ \"version\": \"2.5.0\", \"keywords\": [{ \"name\": \"x\" }] // x, y\n , \"gitignore\": false, \"files\": [ { \"keywords\": [] // z,\n , \"name\": \"a.md\" } ] }")]
    public void Any_layout_is_taken_apart(string old)
    {
        FolderConfigState state = Reader.Read(old, null);

        Assert.False(state.IsClosed, string.Join('\n', state.Errors));
        Assert.Equal("x", Assert.Single(state.Keywords.Own).Name);
    }

    [Fact]
    public void The_object_version_makes_the_same_change()
    {
        JsonDocumentOptions options = new() { CommentHandling = JsonCommentHandling.Skip };
        JsonObject root = JsonNode.Parse(Old, documentOptions: options)!.AsObject();

        new MoveKeywordsToOwnFile().Apply(root);

        Assert.Equal(JsonNode.Parse(ConfigText.RemoveKeywords(Old)!, documentOptions: options)!.ToJsonString(), root.ToJsonString());
    }

    [Fact]
    public void Keywords_that_cant_be_read_close_nothing_and_need_a_version()
    {
        string config = ConfigText.Default([], ConfigVersions.Current);
        foreach (string wrong in new[] { "{", "{ \"keywords\": [{ \"name\": \"x\" }] }", "{ \"version\": \"9.0.0\" }", "{ \"version\": \"1.0.0\", \"useKeywordsFrom\": [] }" })
        {
            FolderConfigState state = Reader.Read(config, null, wrong);
            Assert.False(state.IsClosed);
            Assert.Single(state.KeywordsErrors);
            Assert.False(state.Keywords.SaySomething);
        }
        Assert.Empty(Reader.Read(null, null, "{ \"version\": \"1.0.0\" }").KeywordsErrors);
        Assert.Empty(Reader.Read(null, null, ConfigText.DefaultKeywords(KeywordsVersions.Current)).KeywordsErrors);
    }
}
