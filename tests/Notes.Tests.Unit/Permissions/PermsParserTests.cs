using Notes.Features.Configuration;
using Notes.Features.Permissions;

namespace Notes.Tests.Unit.Permissions;

public sealed class PermsParserTests
{
    private static ParseResult<FolderPerms> Folder(string text, IReadOnlySet<string>? files = null)
        => PermsParser.ParseFolder(text, files);

    private static void AssertInvalid(string text, string expectedError, IReadOnlySet<string>? files = null)
    {
        ParseResult<FolderPerms> result = Folder(text, files);
        Assert.False(result.IsValid, "The permissions should be invalid:\n" + text);
        Assert.Contains(result.Errors, error => error.Contains(expectedError, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_example_of_the_documentation_is_valid()
    {
        const string text = """
            {
                "perms": {
                    "inherit": true,                      // required
                    "rwAllow":      ["g:team-a"],         // may read and write
                    "rwReadOnly":   ["g:team-b", "r:viewer", "u:alice"],   // may read
                    "rwDeny":       [],                   // may not read
                    "cdAllow":      ["g:team-a"],         // may create and delete
                    "cdCreateOnly": ["u:alice"],          // may create
                    "cdDeny":       [],                   // may neither
                    "historyAllow": ["g:team-a"],         // may see earlier states, also of what was deleted since
                    "historyExistingOnly": ["a"],         // may see earlier states of what exists now
                    "historyDeny":  ["u:bob"],            // may not
                    "configAllow":  ["g:team-a"],         // may edit the configuration
                    "configReadonly": ["a"],              // may see it
                    "keywordsAllow": ["g:team-a"],        // may edit the keywords
                    "keywordsReadonly": ["l"]             // may see them
                },
                "files": [                               // required: one entry per file, kept up to date by the app
                    { "name": "plan.md", "perms": { "inherit": true } },
                    { "name": "secret.md", "perms": { "inherit": false, "rwAllow": ["u:alice"] } }
                ]
            }
            """;

        ParseResult<FolderPerms> result = Folder(text);

        Assert.True(result.IsValid, result.ErrorText);
        Assert.True(result.Value!.Perms.Inherit);
        Assert.Contains("g:team-a", result.Value.Perms.RwAllow);
        Assert.Contains("g:team-a", result.Value.Perms.HistoryAllow);
        Assert.Contains("a", result.Value.Perms.HistoryExistingOnly);
        Assert.Contains("u:bob", result.Value.Perms.HistoryDeny);
        Assert.Contains("g:team-a", result.Value.Perms.ConfigAllow);
        Assert.Contains("a", result.Value.Perms.ConfigReadOnly);
        Assert.Contains("g:team-a", result.Value.Perms.KeywordsAllow);
        Assert.Contains("l", result.Value.Perms.KeywordsReadOnly);
        Assert.False(result.Value.FindFile("SECRET.md")!.Inherit);
        Assert.Null(result.Value.FindFile("other.md"));
    }

    [Fact]
    public void Block_comments_are_allowed()
        => Assert.True(Folder("""/* a */ { "perms": { /* b */ "inherit": false }, "files": [] } /* c */""").IsValid);

    [Theory]
    [InlineData("", "empty")]
    [InlineData("   ", "empty")]
    [InlineData("{", "Not valid JSON")]
    [InlineData("[]", "must be an object")]
    [InlineData("null", "must be an object")]
    [InlineData("""{ "perms": { "inherit": true } }""", "files: is required")]
    [InlineData("""{ "files": [] }""", "perms: is required")]
    [InlineData("""{ "perms": {}, "files": [] }""", "perms.inherit: is required")]
    [InlineData("""{ "perms": { "inherit": "true" }, "files": [] }""", "must be true or false")]
    [InlineData("""{ "perms": { "inherit": 1 }, "files": [] }""", "must be true or false")]
    [InlineData("""{ "perms": { "inherit": true, "rwallow": [] }, "files": [] }""", "unknown property")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [], "extra": 1 }""", "unknown property")]
    [InlineData("""{ "perms": { "inherit": true }, "perms": { "inherit": false }, "files": [] }""", "more than once")]
    [InlineData("""{ "perms": { "inherit": true, "inherit": false }, "files": [] }""", "more than once")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": "g:a" }, "files": [] }""", "must be an array")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": [1] }, "files": [] }""", "must be a string")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["alice"] }, "files": [] }""", "is not a principal")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["x:alice"] }, "files": [] }""", "is not a principal")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["u:"] }, "files": [] }""", "is not a principal")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["U:alice"] }, "files": [] }""", "is not a principal")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["u: alice"] }, "files": [] }""", "spaces")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["u:alice "] }, "files": [] }""", "spaces")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["u:al\u0000ice"] }, "files": [] }""", "control characters")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["A"] }, "files": [] }""", "is not a principal")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["u:alice", "u:ALICE"] }, "files": [] }""", "more than once")]
    [InlineData("""{ "perms": { "inherit": true, "rwAllow": ["g:a"], "rwDeny": ["g:a"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "rwReadOnly": ["u:Bob"], "rwDeny": ["u:bob"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "cdAllow": ["r:x"], "cdCreateOnly": ["r:x"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "historyAllow": ["g:a"], "historyDeny": ["g:a"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "historyAllow": ["a"], "historyDeny": ["a"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "historyAllow": ["l"], "historyExistingOnly": ["l"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "historyExistingOnly": ["r:x"], "historyDeny": ["r:x"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "configAllow": ["g:a"], "configDeny": ["g:a"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "keywordsReadonly": ["g:a"], "keywordsDeny": ["g:a"] }, "files": [] }""", "exclude each other")]
    [InlineData("""{ "perms": { "inherit": true, "configReadOnly": ["g:a"] }, "files": [] }""", "unknown property")]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "files": [] }""", "unknown property")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": ".perms.json", "perms": { "inherit": true } } ] }""", "not a name a file can have")]
    [InlineData("""{ "perms": { "inherit": true, "historyAllow": "l" }, "files": [] }""", "must be an array")]
    [InlineData("""{ "perms": { "inherit": true, "historyallow": [] }, "files": [] }""", "unknown property")]
    [InlineData("""{ "perms": { "inherit": true, "historyAllow": ["bob"] }, "files": [] }""", "is not a principal")]
    [InlineData("""{ "perms": { "inherit": true }, "files": {} }""", "must be an array")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ "a.md" ] }""", "must be an object")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": "a.md" } ] }""", "perms: is required")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "perms": { "inherit": true } } ] }""", "name: is required")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": 1, "perms": { "inherit": true } } ] }""", "must be a string")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": "a.md", "perms": { "inherit": true } }, { "name": "A.MD", "perms": { "inherit": true } } ] }""", "more than once")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": "../a.md", "perms": { "inherit": true } } ] }""", "not a name a file can have")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": ".config.json", "perms": { "inherit": true } } ] }""", "not a name a file can have")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": "_", "perms": { "inherit": true } } ] }""", "not a name a file can have")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ { "name": "a.md", "perms": { "inherit": true }, "x": 1 } ] }""", "unknown property")]
    [InlineData("""{ "perms": { "inherit": true, }, "files": [] }""", "Not valid JSON")]
    [InlineData("""{ 'perms': { 'inherit': true }, 'files': [] }""", "Not valid JSON")]
    public void Invalid_permissions_say_why(string text, string expectedError)
        => AssertInvalid(text, expectedError);

    [Theory]
    [InlineData("rwAllow")]
    [InlineData("cdAllow")]
    [InlineData("cdCreateOnly")]
    [InlineData("configAllow")]
    [InlineData("keywordsAllow")]
    public void A_can_never_be_given_anything_that_changes_the_notes(string list)
    {
        AssertInvalid($$"""{ "perms": { "inherit": true, "{{list}}": ["a"] }, "files": [] }""", "can't be in this list");
        AssertInvalid($$"""{ "perms": { "inherit": true }, "files": [ { "name": "f.md", "perms": { "inherit": true, "{{list}}": ["a"] } } ] }""", "can't be in this list");
        Assert.False(PermsParser.ParseFileBody($$"""{ "perms": { "inherit": true, "{{list}}": ["a"] } }""").IsValid);
    }

    [Theory]
    [InlineData("rwReadOnly")]
    [InlineData("rwDeny")]
    [InlineData("cdDeny")]
    [InlineData("historyAllow")]
    [InlineData("historyExistingOnly")]
    [InlineData("historyDeny")]
    [InlineData("configReadonly")]
    [InlineData("configDeny")]
    [InlineData("keywordsReadonly")]
    [InlineData("keywordsDeny")]
    public void A_may_be_allowed_to_read_or_see_the_history_or_be_denied(string list)
        => Assert.True(Folder($$"""{ "perms": { "inherit": true, "{{list}}": ["a"] }, "files": [] }""").IsValid);

    [Theory]
    [InlineData("rwAllow")]
    [InlineData("rwReadOnly")]
    [InlineData("rwDeny")]
    [InlineData("cdAllow")]
    [InlineData("cdCreateOnly")]
    [InlineData("cdDeny")]
    [InlineData("historyAllow")]
    [InlineData("historyExistingOnly")]
    [InlineData("historyDeny")]
    [InlineData("configAllow")]
    [InlineData("keywordsAllow")]
    [InlineData("configReadonly")]
    [InlineData("configDeny")]
    [InlineData("keywordsReadonly")]
    [InlineData("keywordsDeny")]
    public void L_may_be_in_every_list(string list)
        => Assert.True(Folder($$"""{ "perms": { "inherit": true, "{{list}}": ["l"] }, "files": [] }""").IsValid);

    [Fact]
    public void A_principal_may_be_in_one_list_of_each_kind()
        => Assert.True(Folder("""{ "perms": { "inherit": true, "rwDeny": ["g:a"], "cdAllow": ["g:a"], "historyAllow": ["g:a"], "configReadonly": ["g:a"], "keywordsAllow": ["g:a"] }, "files": [] }""").IsValid);

    [Fact]
    public void A_file_entry_may_have_history_lists_of_its_own()
    {
        ParseResult<FolderPerms> result = Folder("""{ "perms": { "inherit": true }, "files": [ { "name": "f.md", "perms": { "inherit": true, "historyDeny": ["u:Alice"] } } ] }""");

        Assert.True(result.IsValid, result.ErrorText);
        Assert.Contains("u:alice", result.Value!.FindFile("f.md")!.HistoryDeny);
        Assert.True(PermsParser.ParseFileBody("""{ "perms": { "inherit": true, "historyAllow": ["a"] } }""").IsValid);
    }

    [Fact]
    public void Saving_needs_every_file_entry_to_be_a_file_of_the_folder()
    {
        const string text = """{ "perms": { "inherit": true }, "files": [ { "name": "gone.md", "perms": { "inherit": true } } ] }""";

        AssertInvalid(text, "there is no file 'gone.md'", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "here.md" });
        // What is in force is read without the files: a file removed from outside doesn't break the folder
        Assert.True(Folder(text).IsValid);
    }

    [Fact]
    public void Too_long_permissions_are_refused()
    {
        string text = """{ "perms": { "inherit": true }, "files": [] }""" + new string(' ', ConfigParser.MaxLength);
        AssertInvalid(text, "too long");
    }

    [Fact]
    public void Too_deep_permissions_are_refused_without_crashing()
    {
        string text = """{ "perms": { "inherit": true }, "files": [] , "x": """ + new string('[', 100) + new string(']', 100) + "}";
        Assert.False(Folder(text).IsValid);
    }

    [Fact]
    public void Principals_are_stored_normalized()
    {
        ParseResult<FolderPerms> result = Folder("""{ "perms": { "inherit": true, "rwAllow": ["u:Alice", "g:Team", "r:Role"] }, "files": [] }""");

        Assert.True(result.IsValid, result.ErrorText);
        Assert.Equal(["g:Team", "r:Role", "u:alice"], result.Value!.Perms.RwAllow.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_body_of_a_file_is_only_its_perms()
    {
        Assert.True(PermsParser.ParseFileBody("""{ "perms": { "inherit": false, "rwAllow": ["u:x"] } }""").IsValid);
        Assert.False(PermsParser.ParseFileBody("""{ "name": "x.md", "perms": { "inherit": false } }""").IsValid);
        Assert.False(PermsParser.ParseFileBody("""{ "perms": { "inherit": false }, "files": [] }""").IsValid);
    }

    [Fact]
    public void Error_messages_hide_the_parser_internals()
    {
        ParseResult<FolderPerms> result = Folder("{\n  \"perms\": ,\n}");

        string error = Assert.Single(result.Errors);
        // Says where (line 2), but nothing of the parser it comes from
        Assert.Matches(@"\b2\b", error);
        Assert.DoesNotContain("LineNumber", error);
        Assert.DoesNotContain("reader options", error);
    }
}
