using Semver;
using Notes.Features.Configuration;
using Notes.Features.Permissions;

namespace Notes.Tests.Unit.Configuration;

/// <summary>
/// Editing the text of a configuration or of permissions (both have <c>files</c>, edited the same) without losing comments, and keeping it valid.
/// </summary>
public sealed class ConfigTextTests
{
    private static readonly string Commented = """
        {
            // who may do what
            "perms": {
                "inherit": true // keep
            },
                    "files": [
                // the plan
                { "name": "plan.md", "perms": { "inherit": true } },
                { "name": "secret.md", "perms": { "inherit": false, "rwAllow": ["u:carol"] } } // carol's
            ]
        }
        """.ReplaceLineEndings("\n");

    private const string CommentedConfig = """
        {
            "gitignore": false, // keep
            "files": [
                // the plan
                { "name": "plan.md" },
                { "name": "secret.md" } // carol's
            ]
        }
        """;

    private static void AssertValid(string? text)
    {
        Assert.NotNull(text);
        ParseResult<FolderPerms> parsed = PermsParser.ParseFolder(text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText + "\n" + text);
    }

    private static void AssertValidConfig(string? text)
    {
        Assert.NotNull(text);
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, existingFiles: null);
        Assert.True(parsed.IsValid, parsed.ErrorText + "\n" + text);
    }

    [Fact]
    public void The_default_is_valid_and_has_an_entry_for_every_file()
    {
        string text = ConfigText.Default(["b.md", "A.md", "it's ü & co.md"], new SemVersion(1, 2, 3));

        AssertValidConfig(text);
        Assert.Contains("\"version\": \"1.2.3\"", text);
        Assert.Equal(["A.md", "b.md", "it's ü & co.md"], ConfigText.FileNames(text));
        AssertValidConfig(ConfigText.Default([], new SemVersion(1, 0, 0)));
        Assert.True(ConfigParser.ParseFileBody(ConfigText.DefaultFileBody()).IsValid);
    }

    [Fact]
    public void The_default_permissions_are_valid_and_have_an_entry_for_every_file()
    {
        string text = ConfigText.DefaultPerms(["b.md", "A.md", "it's ü & co.md"], new SemVersion(1, 2, 3));

        AssertValid(text);
        Assert.Contains("\"version\": \"1.2.3\"", text);
        Assert.Equal(["A.md", "b.md", "it's ü & co.md"], ConfigText.FileNames(text));
        AssertValid(ConfigText.DefaultPerms([], new SemVersion(1, 0, 0)));
        Assert.True(PermsParser.ParseFileBody(ConfigText.DefaultPermsFileBody()).IsValid);
    }

    [Fact]
    public void Adding_a_file_keeps_the_comments()
    {
        string? text = ConfigText.AddFilePerms(Commented, "new.md");

        AssertValid(text);
        Assert.Equal(["plan.md", "secret.md", "new.md"], ConfigText.FileNames(text!));
        Assert.Contains("// the plan", text);
        Assert.Contains("// carol's", text);
        Assert.Contains("// keep", text);
    }

    [Fact]
    public void Adding_a_file_that_has_an_entry_changes_nothing()
        => Assert.Equal(Commented, ConfigText.AddFilePerms(Commented, "PLAN.md"));

    [Fact]
    public void Adding_to_an_empty_list()
    {
        string? text = ConfigText.AddFilePerms("""{ "perms": { "inherit": true }, "files": [] }""", "a.md");
        AssertValid(text);
        Assert.Equal(["a.md"], ConfigText.FileNames(text!));
    }

    /// <summary>
    /// An empty list with a comment in it (as an admin may write it) must stay valid when the first file is added (no trailing comma): an
    /// invalid configuration closes the folder to everyone but admins.
    /// </summary>
    [Fact]
    public void Adding_to_an_empty_list_with_a_comment_keeps_it_valid()
    {
        string? withComment = ConfigText.AddFilePerms("""{ "perms": { "inherit": true }, "files": [ /* none yet */ ] }""", "a.md");
        AssertValid(withComment);
        Assert.Equal(["a.md"], ConfigText.FileNames(withComment!));
    }

    [Theory]
    [InlineData("plan.md")]
    [InlineData("secret.md")]
    public void Removing_a_file_keeps_the_rest_valid(string name)
    {
        string? text = ConfigText.RemoveFile(Commented, name);

        AssertValid(text);
        Assert.DoesNotContain(name, ConfigText.FileNames(text!)!);
        Assert.Single(ConfigText.FileNames(text!)!);
    }

    [Fact]
    public void Removing_every_file_one_by_one()
    {
        string text = ConfigText.DefaultPerms(["a.md", "b.md", "c.md"], new SemVersion(1, 0, 0));
        foreach (string name in new[] { "b.md", "c.md", "a.md" })
        {
            text = ConfigText.RemoveFile(text, name)!;
            AssertValid(text);
        }

        Assert.Empty(ConfigText.FileNames(text)!);
    }

    [Fact]
    public void Renaming_a_file_only_changes_its_name()
    {
        string? text = ConfigText.RenameFile(Commented, "secret.md", "renamed 'x'.md");

        AssertValid(text);
        Assert.Equal(["plan.md", "renamed 'x'.md"], ConfigText.FileNames(text!));
        Assert.Contains("// carol's", text);
        Assert.False(PermsParser.ParseFolder(text!, null).Value!.FindFile("renamed 'x'.md")!.Inherit);
    }

    /// <summary>
    /// An entry stays when its file is removed from outside the app (security specification: entries apply by name, whether or not the file
    /// exists). Renaming another file to that name must not leave the folder with two entries of the same name, which makes the configuration
    /// invalid and closes the whole folder to everyone but admins. The left over entry goes; the file keeps its own.
    /// </summary>
    [Fact]
    public void Renaming_a_file_to_a_name_that_still_has_an_entry_keeps_the_configuration_valid()
    {
        string? text = ConfigText.RenameFile(Commented, "plan.md", "secret.md");

        AssertValid(text);
        Assert.Equal(["secret.md"], ConfigText.FileNames(text!));
        Assert.True(PermsParser.ParseFolder(text!, null).Value!.FindFile("secret.md")!.Inherit);
        Assert.Contains("// the plan", text);
    }

    [Fact]
    public void Renaming_a_file_without_an_entry_onto_a_left_over_one_removes_it()
    {
        string? text = ConfigText.RenameFile(Commented, "other.md", "secret.md");

        AssertValid(text);
        Assert.Equal(["plan.md"], ConfigText.FileNames(text!));
    }

    [Fact]
    public void Changing_only_the_case_keeps_the_entry()
    {
        string? text = ConfigText.RenameFile(Commented, "secret.md", "SECRET.md");

        Assert.Equal(["plan.md", "SECRET.md"], ConfigText.FileNames(text!));
        Assert.False(PermsParser.ParseFolder(text!, null).Value!.FindFile("secret.md")!.Inherit);
    }

    [Fact]
    public void The_entry_of_a_file_without_its_name_and_back()
    {
        string? body = ConfigText.GetFileBody(Commented, "secret.md");

        Assert.NotNull(body);
        Assert.DoesNotContain("\"name\"", body);
        Assert.True(PermsParser.ParseFileBody(body).IsValid, body);

        string? updated = ConfigText.SetFileBody(Commented, "secret.md", """
            {
                // still carol's, and alice reads
                "perms": { "inherit": false, "rwAllow": ["u:carol"], "rwReadOnly": ["u:alice"] }
            }
            """);
        AssertValid(updated);
        Assert.Contains("still carol's", updated);
        Assert.Contains("u:alice", PermsParser.ParseFolder(updated!, null).Value!.FindFile("secret.md")!.RwReadOnly);
        Assert.Equal(["plan.md", "secret.md"], ConfigText.FileNames(updated!));
    }

    /// <summary>
    /// A comment above the opening brace is moved inside the object, on a line of its own: if the object is on one line, the rest of that
    /// line must not end up behind the "//".
    /// </summary>
    [Fact]
    public void A_comment_above_a_one_line_entry_of_a_file_is_kept_without_breaking_it()
    {
        string? updated = ConfigText.SetFileBody(Commented, "secret.md", """
            // still carol's
            { "perms": { "inherit": false, "rwAllow": ["u:carol"] } }
            """);

        AssertValid(updated);
        Assert.Contains("still carol's", updated);
    }

    [Fact]
    public void Setting_the_entry_of_a_file_without_one_adds_it()
    {
        string? updated = ConfigText.SetFileBody(Commented, "new.md", """{ "perms": { "inherit": false } }""");

        AssertValid(updated);
        Assert.Equal(["plan.md", "secret.md", "new.md"], ConfigText.FileNames(updated!));
    }

    [Fact]
    public void A_body_that_tries_to_set_its_own_name_does_not_get_another_files_entry()
    {
        // The name is the file's own: a body with "name" in it is refused by the parser before it gets here, and if it did get here the
        // result must not be valid with two names in one entry
        string? updated = ConfigText.SetFileBody(Commented, "plan.md", """{ "name": "secret.md", "perms": { "inherit": true, "rwAllow": ["u:mallory"] } }""");

        if (updated is not null)
            Assert.False(PermsParser.ParseFolder(updated, null).IsValid);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{ "perms": { "inherit": true } }""")]
    [InlineData("""{ "perms": { "inherit": true }, "files": {} }""")]
    [InlineData("""{ "perms": { "inherit": true }, "files": [ 1 ] }""")]
    public void Text_that_can_not_be_edited_gives_null(string text)
    {
        Assert.Null(ConfigText.AddFilePerms(text, "a.md"));
        Assert.Null(ConfigText.RemoveFile(text, "a.md"));
        Assert.Null(ConfigText.RenameFile(text, "a.md", "b.md"));
        Assert.Null(ConfigText.SetFileBody(text, "a.md", """{ "perms": { "inherit": true } }"""));
    }

    [Fact]
    public void A_body_that_is_not_an_object_gives_null()
        => Assert.Null(ConfigText.SetFileBody(Commented, "plan.md", "[]"));

    [Fact]
    public void Only_the_files_array_of_the_root_object_is_edited()
    {
        const string text = """{ "perms": { "inherit": true }, "files": [ { "name": "a.md", "perms": { "inherit": true } } ] }""";
        const string nested = """{ "x": { "files": [] }, "perms": { "inherit": true }, "files": [] }""";

        Assert.Equal(["a.md"], ConfigText.FileNames(text));
        string? added = ConfigText.AddFilePerms(nested, "a.md");
        Assert.Contains("\"x\": { \"files\": [] }", added);
    }

    [Fact]
    public void Setting_the_version_adds_it_first_and_keeps_the_comments()
    {
        string? text = ConfigText.SetVersion(Commented, new SemVersion(1, 0, 0));

        AssertValid(text);
        Assert.StartsWith("{\n    \"version\": \"1.0.0\",\n    // who may do what", text);
        Assert.Contains("// the plan", text);
        Assert.Contains("// carol's", text);
        Assert.Contains("// keep", text);
    }

    [Fact]
    public void Setting_the_version_replaces_the_one_there_is()
    {
        string? text = ConfigText.SetVersion("""{ "perms": { "inherit": true }, /* v */ "version": "1.0.0" /* x */, "files": [] }""", new SemVersion(2, 1, 0));

        Assert.Equal("""{ "perms": { "inherit": true }, /* v */ "version": "2.1.0" /* x */, "files": [] }""", text);
    }

    [Fact]
    public void Setting_the_version_on_one_line_stays_on_it()
    {
        string? text = ConfigText.SetVersion("""{ "perms": { "inherit": true }, "files": [] }""", new SemVersion(1, 0, 0));

        Assert.Equal("""{ "version": "1.0.0", "perms": { "inherit": true }, "files": [] }""", text);
        AssertValid(text);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("")]
    public void The_version_can_not_be_set_in_text_that_is_not_an_object(string text)
        => Assert.Null(ConfigText.SetVersion(text, new SemVersion(1, 0, 0)));

    [Fact]
    public void Non_ascii_names_and_comments_survive()
    {
        string text = "{ \"perms\": { \"inherit\": true }, // ümlauts 🎉\n \"files\": [ { \"name\": \"日本.md\", \"perms\": { \"inherit\": true } } ] }";

        string? renamed = ConfigText.RenameFile(text, "日本.md", "ü.md");
        AssertValid(renamed);
        Assert.Contains("// ümlauts 🎉", renamed);
        Assert.Equal(["ü.md"], ConfigText.FileNames(renamed!));
        string? added = ConfigText.AddFilePerms(renamed!, "🎉.md");
        Assert.Equal(["ü.md", "🎉.md"], ConfigText.FileNames(added!));
    }

    [Fact]
    public void A_property_of_a_file_is_set_and_removed_without_touching_the_rest()
    {
        string? pending = ConfigText.SetFileProperty(CommentedConfig, "plan.md", ConfigParser.UnzipPendingKey, "true");
        AssertValidConfig(pending);
        Assert.True(ConfigParser.ParseFolder(pending!, existingFiles: null).Value!.FindFile("plan.md")!.UnzipPending);
        Assert.Contains("// carol's", pending);

        string? failed = ConfigText.SetFileProperty(ConfigText.RemoveFileProperties(pending!, "plan.md", [ConfigParser.UnzipPendingKey])!,
            "plan.md", ConfigParser.UnzipErrorKey, "\"it is \\\"damaged\\\"\"");
        AssertValidConfig(failed);
        FileEntry entry = ConfigParser.ParseFolder(failed!, existingFiles: null).Value!.FindFile("plan.md")!;
        Assert.False(entry.UnzipPending);
        Assert.Equal("it is \"damaged\"", entry.UnzipError);

        string? cleared = ConfigText.RemoveFileProperties(failed!, "plan.md", ConfigParser.UnzipKeys);
        AssertValidConfig(cleared);
        Assert.Null(ConfigParser.ParseFolder(cleared!, existingFiles: null).Value!.FindFile("plan.md")!.UnzipError);
        Assert.Contains("// the plan", cleared);
    }

    [Fact]
    public void A_file_without_an_entry_gets_one_for_its_property()
    {
        string? text = ConfigText.SetFileProperty(CommentedConfig, "new.zip", ConfigParser.UnzipPendingKey, "true");

        AssertValidConfig(text);
        Assert.True(ConfigParser.ParseFolder(text!, existingFiles: null).Value!.FindFile("new.zip")!.UnzipPending);
    }

    [Theory]
    [InlineData("{ \"a\": 1, \"b\": 2, \"c\": 3 }", "{ \"a\": 1, \"c\": 3 }")]
    [InlineData("{ \"a\": 1, \"b\": 2 }", "{ \"a\": 1 }")]
    [InlineData("{ \"b\": 2 }", "{  }")]
    public void Removing_a_property_takes_its_comma_along(string text, string expected)
        => Assert.Equal(expected, ConfigText.RemoveProperties(text, ["b"]));

    [Fact]
    public void A_file_body_with_an_unzip_mark_is_valid()
        => Assert.True(ConfigParser.ParseFileBody("{ \"unzipError\": \"x\" }").IsValid);

    [Fact]
    public void An_entry_of_a_configuration_needs_nothing_but_its_name()
    {
        string? added = ConfigText.AddFile(CommentedConfig, "new.md");
        AssertValidConfig(added);
        Assert.Equal(["plan.md", "secret.md", "new.md"], ConfigText.FileNames(added!));
        Assert.Equal("{}", ConfigText.GetFileBody(added!, "new.md")!.Trim());

        string? set = ConfigText.SetFileBody(added!, "new.md", """{ "options": { "pinned": true } }""");
        AssertValidConfig(set);
        string? emptied = ConfigText.SetFileBody(set!, "new.md", "{}\n");
        AssertValidConfig(emptied);
        AssertValidConfig(ConfigText.SetFileBody(CommentedConfig, "other.md", "{\n    // nothing yet\n}\n"));
        AssertValidConfig(ConfigText.SetFileBody(CommentedConfig, "plan.md", "// nothing\n{}"));
    }

    // ---- Entries that a user isn't shown

    [Theory]
    [InlineData("plan.md")]
    [InlineData("secret.md")]
    public void An_entry_is_taken_out_with_its_comments_and_put_back(string name)
    {
        (string text, string entry) = ConfigText.TakeFile(CommentedConfig, name)!.Value;

        AssertValidConfig(text);
        Assert.DoesNotContain(name, text);
        Assert.Contains("// keep", text);
        string comment = name == "plan.md" ? "// the plan" : "// carol's";
        Assert.DoesNotContain(comment, text);
        string? back = ConfigText.PutBackFile(text, entry);
        AssertValidConfig(back);
        Assert.Contains(comment, back);
        Assert.Equal(2, ConfigText.FileNames(back!)!.Count);
    }

    [Theory]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "a.md" }, { "name": "x.md" }, { "name": "b.md" } ] }""")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "x.md" } ] }""")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "a.md" } /* one */, /* two */ { "name": "x.md" } /* three */ ] }""")]
    [InlineData("{ \"gitignore\": false, \"files\": [\n { \"name\": \"a.md\" } // a, b\n , { \"name\": \"x.md\" } // x, y\n ] }")]
    public void Taking_an_entry_out_leaves_the_text_valid_however_it_is_laid_out(string text)
    {
        (string without, _) = ConfigText.TakeFile(text, "x.md")!.Value;

        AssertValidConfig(without);
        Assert.DoesNotContain("x.md", without);
        Assert.Equal(ConfigText.FileNames(text)!.Count - 1, ConfigText.FileNames(without)!.Count);
    }

    [Fact]
    public void Hashes_are_hidden_also_in_comments()
    {
        string hash = Notes.Features.Passwords.PasswordHashing.Hash("pw", 4);
        string text = $$"""
            {
                // was "{{hash}}"
                "passwordHash": "{{hash}}",
                "gitignore": false,
                "files": [ { "name": "a.md", "passwordHash": "{{hash.Replace("$", "\\u0024")}}" } ]
            }
            """;

        string hidden = ConfigText.HideHashes(text)!;

        Assert.DoesNotContain(hash[7..], hidden);
        Assert.Equal(3, hidden.Split(ConfigText.HiddenHash).Length - 1);
    }

    [Theory]
    // No options yet, none that are redirects, and some
    [InlineData("""
        {
            // keep
            "gitignore": false, "files": []
        }
        """)]
    [InlineData("""
        {
            "options": {}, // keep
            "gitignore": false, "files": []
        }
        """)]
    [InlineData("""
        {
            "options": {
                "zoom": 120 // keep
            },
            "gitignore": false, "files": []
        }
        """)]
    [InlineData("""
        {
            "options": { "redirects": { "old": "/a" /* keep */ } },
            "gitignore": false, "files": []
        }
        """)]
    [InlineData("""
        {
            "options": {
                "redirects": {
                    // keep
                    "old": "/a",
                    "Plan": null
                }
            },
            "gitignore": false, "files": []
        }
        """)]
    public void A_redirect_is_set_and_everything_else_stays(string text)
    {
        const string redirect = "{ \"to\": \"/b\", \"listed\": true }";
        text = text.ReplaceLineEndings("\n");

        string? once = ConfigText.SetRedirect(text, "plan", redirect, replaced: text.Contains("\"Plan\"") ? "Plan" : null);
        AssertValidConfig(once);
        string? twice = ConfigText.SetRedirect(once!, "ü & co", redirect);
        AssertValidConfig(twice);

        Assert.Contains("keep", twice);
        Assert.DoesNotContain("Plan", twice);
        FolderConfig config = ConfigParser.ParseFolder(twice!, existingFiles: null).Value!;
        Assert.Equal(text.Contains("\"old\"") ? ["old", "plan", "ü & co"] : ["plan", "ü & co"], config.Options.Redirects.Keys.Order(StringComparer.Ordinal));
        Assert.True(config.Options.Redirects["plan"] is { To: "/b", Listed: true });
    }

    [Fact]
    public void The_first_redirect_gets_a_line_of_its_own_and_so_do_the_next()
    {
        const string text = "{\n    \"options\": {},\n    \"files\": []\n}";

        string? first = ConfigText.SetRedirect(text, "a", "\"/a\"");
        Assert.Equal("{\n    \"options\": {\n        \"redirects\": {\n            \"a\": \"/a\"\n        }\n    },\n    \"files\": []\n}", first);
        Assert.Contains("\n            \"b\": \"/b\",\n            \"a\": \"/a\"\n        }", ConfigText.SetRedirect(first!, "b", "\"/b\""));
    }

    [Theory]
    [InlineData("""{ "options": {}, "files": [] }""", null, """{ "options": { "pinned": true }, "files": [] }""")]
    [InlineData("""{ "options": { "zoom": 120 /* keep */ }, "files": [] }""", null, """{ "options": { "pinned": true, "zoom": 120 /* keep */ }, "files": [] }""")]
    [InlineData("""{ "files": [{ "name": "a.md" }] }""", "a.md", """{ "files": [{ "name": "a.md", "options": { "pinned": true } }] }""")]
    [InlineData("""{ "files": [{ "name": "a.md", "options": { "title": "A" } }] }""", "a.md", """{ "files": [{ "name": "a.md", "options": { "pinned": true, "title": "A" } }] }""")]
    [InlineData("""{ "files": [{ "name": "a.md", "options": { "pinned": false } }] }""", "a.md", """{ "files": [{ "name": "a.md", "options": { "pinned": true } }] }""")]
    public void An_option_is_set_for_a_folder_or_a_file(string text, string? file, string expected)
        => Assert.Equal(JsonOf(expected), JsonOf(ConfigText.SetOption(text, file, "pinned", "true")!));

    [Theory]
    [InlineData("""{ "options": { "pinned": true }, "files": [] }""", null, """{ "options": {}, "files": [] }""")]
    [InlineData("""{ "options": { "zoom": 120, "pinned": true }, "files": [] }""", null, """{ "options": { "zoom": 120 }, "files": [] }""")]
    [InlineData("""{ "files": [{ "name": "a.md", "options": { "pinned": true } }] }""", "a.md", """{ "files": [{ "name": "a.md" }] }""")]
    [InlineData("""{ "files": [{ "name": "a.md", "options": { "pinned": true, "title": "A" } }] }""", "a.md", """{ "files": [{ "name": "a.md", "options": { "title": "A" } }] }""")]
    [InlineData("""{ "files": [] }""", null, """{ "files": [] }""")]
    [InlineData("""{ "files": [] }""", "a.md", """{ "files": [] }""")]
    public void An_option_is_taken_away_from_a_folder_or_a_file(string text, string? file, string expected)
        => Assert.Equal(JsonOf(expected), JsonOf(ConfigText.SetOption(text, file, "pinned", null)!));

    [Fact]
    public void Setting_an_option_and_taking_it_away_leaves_the_text_and_its_comments_as_they_were()
    {
        const string text = "{\n    // folder\n    \"options\": {\n        // zoom\n        \"zoom\": 120\n    },\n    \"files\": [\n"
                            + "        { \"name\": \"a.md\" }, // a\n        { \"name\": \"b.md\" }\n    ]\n}\n";
        foreach (string? file in new[] { null, "a.md", "b.md" })
            Assert.Equal(text, ConfigText.SetOption(ConfigText.SetOption(text, file, "pinned", "true")!, file, "pinned", null));
    }

    private static string JsonOf(string text)
        => System.Text.Json.Nodes.JsonNode.Parse(text, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!.ToJsonString();

    private const string TwoRedirects = "{\n    // mine\n    \"options\": {\n        \"redirects\": {\n            // first\n            \"a\": { \"to\": \"/a\", \"listed\": true },\n"
                                        + "            \"b\": \"/b\"\n        }\n    },\n    \"files\": []\n}\n";

    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    public void A_redirect_is_taken_away_and_the_other_stays(string shortName)
    {
        string changed = ConfigText.RemoveRedirect(TwoRedirects, shortName)!;

        Assert.Equal(shortName == "a" ? """{"options":{"redirects":{"b":"/b"}},"files":[]}""" : """{"options":{"redirects":{"a":{"to":"/a","listed":true}}},"files":[]}""",
            JsonOf(changed));
        Assert.Contains("// mine", changed);
        Assert.Null(ConfigText.RemoveRedirect(changed, shortName));
    }

    [Fact]
    public void Without_its_last_redirect_a_folder_has_no_redirects_any_more()
        => Assert.Equal("""{"options":{"zoom":120}}""",
            JsonOf(ConfigText.RemoveRedirect("""{ "options": { "zoom": 120, "redirects": { "a": "/a" } } }""", "a")!));

    [Fact]
    public void Pinning_a_redirect_and_unpinning_it_leaves_the_text_and_its_comments_as_they_were()
    {
        string pinned = ConfigText.SetRedirectPinned(TwoRedirects, "a", pinned: true)!;

        Assert.Contains("\"pinned\": true", pinned);
        Assert.Equal(TwoRedirects, ConfigText.SetRedirectPinned(pinned, "a", pinned: false));
        // One that is only its target says more now
        Assert.Contains("""{"pinned":true,"to":"/b"}""", JsonOf(ConfigText.SetRedirectPinned(TwoRedirects, "b", pinned: true)!));
        Assert.Null(ConfigText.SetRedirectPinned(TwoRedirects, "c", pinned: true));
    }
}
