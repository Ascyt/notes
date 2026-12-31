using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Preferences;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Users;

namespace Notes.Tests.Unit.Preferences;

/// <summary>A user's <c>preferences.json</c> (docs/preferences/layers.md, A user's preferences): what it may say, and how the store keeps it.</summary>
public sealed class UserPreferencesTests : IDisposable
{
    private readonly TempNotes _notes = new();
    private readonly UserPreferencesStore _store;

    public UserPreferencesTests()
        => _store = new UserPreferencesStore(_notes.Locations, _notes.Config, PreferencesTexts.Default, NullLogger<UserPreferencesStore>.Instance);

    public void Dispose() => _notes.Dispose();

    private static ParseResult<UserPreferences> Parse(string text) => UserPreferencesParser.Parse(text, PreferencesTexts.Default, 2048);

    private string FileOf(string userId) => Path.Combine(_notes.Root, "_", "users", userId, UserPreferencesStore.FileName);

    [Fact]
    public void The_example_of_the_documentation_is_valid()
    {
        ParseResult<UserPreferences> parsed = Parse("""
            {
                "version": "1.0.0",
                // About the user themselves, shown to others.
                "profile": { "displayName": "Alice", "color": "#3B82F6" },
                "entries": [
                    { "path": "/", "options": { "theme": "dark", "autoSave": false } },
                    { "path": "/work", "options": { "ordering": { "by": "modified" } } },
                    { "path": "/work/archive", "options": { "lock": "hidden" } },
                    { "path": "/work/plan.md", "options": { "pinned": true, "title": "Plan" } },
                    { "path": "/projects", "inherit": false, "options": {} }
                ]
            }
            """);

        Assert.True(parsed.IsValid, parsed.ErrorText);
        UserPreferences preferences = parsed.Value!;
        Assert.Equal("Alice", preferences.Profile.DisplayName);
        Assert.Equal("#3b82f6", preferences.Profile.Color);
        Assert.Equal("dark", preferences.OptionsOf("")!.Settings[OptionSettings.Theme]!.GetValue<string>());
        Assert.NotNull(preferences.OptionsOf("WORK/Plan.md"));
        Assert.False(preferences.OptionsOf("projects")!.Inherit);
        Assert.Null(preferences.OptionsOf("elsewhere"));
    }

    [Theory]
    [InlineData("""{ "entries": [] }""")]
    [InlineData("""{ "version": "4.0.0" }""")]
    [InlineData("""{ "version": "1.0" }""")]
    [InlineData("""{ "version": "1.0.0", "other": 1 }""")]
    [InlineData("""{ "version": "3.5.0", "enabled": "false" }""")]
    [InlineData("""{ "version": "3.5.0", "enabled": null }""")]
    [InlineData("""{ "version": "1.0.0", "profile": { "color": "blue" } }""")]
    [InlineData("""{ "version": "1.0.0", "profile": { "displayName": "" } }""")]
    [InlineData("""{ "version": "1.0.0", "profile": { "displayName": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" } }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "work", "options": {} } ] }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "/work/../x", "options": {} } ] }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "/_/users", "options": {} } ] }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "/a", "options": {} }, { "path": "/A", "options": {} } ] }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "/a" } ] }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "/a", "options": { "inherit": false } } ] }""")]
    [InlineData("""{ "version": "1.0.0", "entries": [ { "path": "/a", "options": { "lock": "frozen" } } ] }""")]
    public void Anything_else_is_refused(string text)
        => Assert.False(Parse(text).IsValid);

    [Fact]
    public void Setting_an_entry_writes_the_file_and_counts_at_once_and_an_empty_block_removes_it()
    {
        OptionsBlock hidden = OptionsBlock.Empty with { Settings = new Dictionary<string, System.Text.Json.Nodes.JsonNode?> { ["lock"] = "hidden" } };

        Assert.Empty(_store.SetEntry("alice-id", "work/archive", hidden));

        Assert.NotNull(_store.Get("alice-id").Counting.OptionsOf("work/archive"));
        Assert.True(Parse(File.ReadAllText(FileOf("alice-id"))).IsValid);
        Assert.Empty(_store.SetEntry("alice-id", "work/archive", OptionsBlock.Empty));
        Assert.Null(_store.Get("alice-id").Counting.OptionsOf("work/archive"));
        Assert.Empty(_store.Get("bob-id").Counting.Entries);
    }

    [Fact]
    public void Entries_that_are_set_never_make_a_file_that_is_too_long_to_be_read()
    {
        OptionsBlock large = OptionsBlock.Empty with
        {
            Redirects = Enumerable.Range(0, 900).ToDictionary(i => "r" + i, Redirect? (i) => new("https://example.com/" + new string('a', 500) + i))
        };

        List<bool> saved = [.. Enumerable.Range(0, 4).Select(i => _store.SetEntry("alice-id", "d" + i, large).Count == 0)];

        Assert.Contains(true, saved);
        Assert.Contains(false, saved);
        AssertReadAsSaved(saved.Count(isSaved => isSaved));
    }

    [Fact]
    public void Entries_that_are_set_are_never_more_than_can_be_read()
    {
        OptionsBlock pinned = OptionsBlock.Empty with { Settings = new Dictionary<string, System.Text.Json.Nodes.JsonNode?> { ["pinned"] = true } };
        string most = string.Join(",", Enumerable.Range(0, UserPreferencesParser.MaxEntries).Select(i => $"{{\"path\":\"/e{i}\",\"options\":{{}}}}"));
        Assert.Empty(_store.SaveText("alice-id", $$"""{"version":"3.5.0","entries":[{{most}}]}"""));

        Assert.NotEmpty(_store.SetEntry("alice-id", "one-more", pinned));

        AssertReadAsSaved(UserPreferencesParser.MaxEntries);
    }

    /// <summary>What is read after a restart is what counted before it.</summary>
    private void AssertReadAsSaved(int entries)
    {
        Assert.Equal(entries, _store.Get("alice-id").Counting.Entries.Count);
        _store.LoadAll();
        Assert.Empty(_store.Get("alice-id").Errors);
        Assert.Equal(entries, _store.Get("alice-id").Counting.Entries.Count);
    }

    [Fact]
    public void Saving_text_keeps_it_as_it_is_and_refuses_what_is_invalid()
    {
        const string text = "{\n    // mine\n    \"version\": \"3.5.0\",\n    \"entries\": [ { \"path\": \"/\", \"options\": { \"zoom\": 120 } } ]\n}\n";

        Assert.Empty(_store.SaveText("alice-id", text));
        Assert.Equal(text, File.ReadAllText(FileOf("alice-id")));
        Assert.NotEmpty(_store.SaveText("alice-id", "{ \"version\": \"1.0.0\", \"entries\": 1 }"));
        Assert.Equal(text, File.ReadAllText(FileOf("alice-id")));
    }

    [Fact]
    public void A_file_changed_by_hand_counts_after_the_rescan_and_an_invalid_one_not_at_all()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FileOf("alice-id"))!);
        File.WriteAllText(FileOf("alice-id"), """{ "version": "1.0.0", "entries": [ { "path": "/", "options": { "theme": "dark" } } ] }""");
        _store.LoadAll();
        Assert.NotNull(_store.Get("alice-id").Counting.OptionsOf(""));

        File.WriteAllText(FileOf("alice-id"), """{ "version": "1.0.0", "entries": "broken" }""");
        File.SetLastWriteTimeUtc(FileOf("alice-id"), DateTime.UtcNow.AddMinutes(1));
        Assert.NotNull(_store.Get("alice-id").Counting.OptionsOf(""));
        _store.Rescan();

        UserPreferencesState state = _store.Get("alice-id");
        Assert.Null(state.Preferences);
        Assert.NotEmpty(state.Errors);
        Assert.Empty(state.Counting.Entries);
        // (What it holds would be lost: nothing is changed in it until it is fixed)
        Assert.NotEmpty(_store.SetEntry("alice-id", "", OptionsBlock.Empty));
    }

    [Fact]
    public void A_file_of_1_0_0_is_brought_up_to_date_with_its_comments_when_it_is_read()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FileOf("alice-id"))!);
        File.WriteAllText(FileOf("alice-id"), """
            { "version": "1.0.0", /* me */ "profile": { "displayName": "Al" },
              "entries": [ { "path": "/displayName", "options": { "displayName": "Plan", "redirects": { "a": { "to": "/b", "displayName": "B" } } } } ] }
            """);

        _store.LoadAll();

        UserPreferences preferences = _store.Get("alice-id").Counting;
        Assert.Equal("Al", preferences.Profile.DisplayName);
        Assert.Equal("B", preferences.OptionsOf("displayName")!.Redirects["a"]!.Title);
        Assert.Equal("""
            { "version": "3.5.0", /* me */ "profile": { "displayName": "Al" },
              "entries": [ { "path": "/displayName", "options": { "title": "Plan", "redirects": { "a": { "to": "/b", "title": "B" } } } } ] }
            """, File.ReadAllText(FileOf("alice-id")));
    }

    [Fact]
    public void A_file_of_2_0_0_gets_the_display_name_of_its_profile_back_and_keeps_its_titles()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FileOf("alice-id"))!);
        File.WriteAllText(FileOf("alice-id"), """
            { "version": "2.0.0", "profile": { "title": "Al", "color": null }, "entries": [ { "path": "/title", "options": { "title": "Plan" } } ] }
            """);

        _store.LoadAll();

        Assert.Equal("Al", _store.Get("alice-id").Counting.Profile.DisplayName);
        Assert.Equal("""
            { "version": "3.5.0", "profile": { "displayName": "Al", "color": null }, "entries": [ { "path": "/title", "options": { "title": "Plan" } } ] }
            """, File.ReadAllText(FileOf("alice-id")));
    }

    [Fact]
    public void A_file_of_3_2_0_gets_the_new_name_of_the_option_of_new_directories()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FileOf("alice-id"))!);
        File.WriteAllText(FileOf("alice-id"), """
            { "version": "3.2.0", "entries": [ { "path": "/newFolderName", "options": { "newFolderName": "x", "redirects": { "newFolderName": "/b" } } } ] }
            """);

        _store.LoadAll();

        Assert.Equal("""
            { "version": "3.5.0", "entries": [ { "path": "/newFolderName", "options": { "newDirectoryName": "x", "redirects": { "newFolderName": "/b" } } } ] }
            """, File.ReadAllText(FileOf("alice-id")));
    }

    [Fact]
    public void While_disabled_only_the_theme_counts_and_everything_is_kept()
    {
        Assert.Empty(_store.SaveText("alice-id", """
            {
                "version": "3.5.0",
                // mine
                "profile": { "displayName": "Al" },
                "entries": [
                    { "path": "/", "options": { "theme": "dark", "zoom": 120, "redirects": { "a": "/b" } } },
                    { "path": "/b", "inherit": false, "options": { "pinned": true } }
                ]
            }
            """));
        Assert.True(_store.Get("alice-id").Preferences!.Enabled);

        Assert.Empty(_store.SetEnabled("alice-id", false));

        UserPreferencesState state = _store.Get("alice-id");
        Assert.Equal([OptionSettings.Theme], state.Counting.OptionsOf("")!.Settings.Keys);
        Assert.Empty(state.Counting.OptionsOf("")!.Redirects);
        // (Its theme is still not that of the root)
        Assert.False(state.Counting.OptionsOf("b")!.Inherit);
        Assert.Empty(state.Counting.OptionsOf("b")!.Settings);
        Assert.Equal("Al", state.Counting.Profile.DisplayName);
        Assert.Contains("// mine", File.ReadAllText(FileOf("alice-id")));

        // What is set meanwhile is kept with the rest, and doesn't enable them
        OptionsBlock hidden = OptionsBlock.Empty with { Settings = new Dictionary<string, System.Text.Json.Nodes.JsonNode?> { ["lock"] = "hidden" } };
        Assert.Empty(_store.SetEntry("alice-id", "c", hidden));
        _store.LoadAll();
        Assert.False(_store.Get("alice-id").Preferences!.Enabled);

        Assert.Empty(_store.SetEnabled("alice-id", true));
        Assert.Equal(3, _store.Get("alice-id").Counting.Entries.Count);
        Assert.Equal(120, _store.Get("alice-id").Counting.OptionsOf("")!.Settings["zoom"]!.GetValue<int>());
    }

    [Fact]
    public void Disabling_works_without_a_file_and_never_changes_an_invalid_one()
    {
        Assert.Empty(_store.SetEnabled("alice-id", false));
        _store.LoadAll();
        Assert.False(_store.Get("alice-id").Preferences!.Enabled);

        const string invalid = """{ "version": "3.5.0", "entries": "broken" }""";
        File.WriteAllText(FileOf("alice-id"), invalid);
        _store.LoadAll();
        Assert.NotEmpty(_store.SetEnabled("alice-id", true));
        Assert.Equal(invalid, File.ReadAllText(FileOf("alice-id")));
    }

    [Fact]
    public void A_user_id_that_isnt_safe_as_a_name_gets_a_folder_named_after_its_hash()
    {
        Assert.Empty(_store.SetEntry("../evil", "", OptionsBlock.Empty with { Inherit = false }));

        Assert.False(File.Exists(Path.Combine(_notes.Root, "_", "evil", UserPreferencesStore.FileName)));
        Assert.Single(Directory.GetDirectories(Path.Combine(_notes.Root, "_", "users")), folder => Path.GetFileName(folder).Length == 64);
    }

    [Fact]
    public void What_the_app_writes_it_reads_again()
    {
        OptionsBlock block = OptionsBlock.Empty with
        {
            Inherit = false,
            Settings = new Dictionary<string, System.Text.Json.Nodes.JsonNode?> { ["ordering.by"] = "size", ["title"] = null },
            Redirects = new Dictionary<string, Redirect?>(StringComparer.OrdinalIgnoreCase) 
            {
                ["a"] = new("/b", Listed: true), ["c"] = null, ["named"] = new("/b", Listed: false, "Not listed"), ["all"] = new("/b", Listed: true, "B", Pinned: true),
                ["pinned"] = new("/b", Pinned: true)
            }
        };
        UserPreferences preferences = new(new UserProfile("Al", null), [new PreferencesEntry("x/y", block)]);

        ParseResult<UserPreferences> parsed = Parse(UserPreferencesText.Of(preferences));

        Assert.True(parsed.IsValid, parsed.ErrorText);
        OptionsBlock read = parsed.Value!.OptionsOf("x/y")!;
        Assert.False(read.Inherit);
        Assert.Equal("size", read.Settings["ordering.by"]!.GetValue<string>());
        Assert.True(read.TryGet("title", out System.Text.Json.Nodes.JsonNode? automatic) && automatic is null);
        Assert.Equal(new Redirect("/b", Listed: true), read.Redirects["a"]);
        Assert.Null(read.Redirects["c"]);
        Assert.Equal(new Redirect("/b", Listed: false, "Not listed"), read.Redirects["named"]);
        Assert.Equal(new Redirect("/b", Listed: true, "B", Pinned: true), read.Redirects["all"]);
        Assert.Equal(new Redirect("/b", Pinned: true), read.Redirects["pinned"]);
    }
}
