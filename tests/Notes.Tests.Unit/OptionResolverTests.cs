using System.Text.Json.Nodes;
using Microsoft.Extensions.Primitives;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Preferences.Users;

namespace Notes.Tests.Unit;

/// <summary>Which layer decides an option (docs/preferences/layers.md), as <see cref="OptionResolver"/> decides it.</summary>
public sealed class OptionResolverTests : IDisposable
{
    private readonly TempNotes _notes = new();
    private readonly OptionResolver _resolver;

    public OptionResolverTests()
    {
        _resolver = new OptionResolver(_notes.Locations, _notes.Store);
        _notes.Files.File("photos/a.jpg");
        _notes.Files.File("photos/2026/b.jpg");
        _notes.Files.File("plan.md");
    }

    public void Dispose() => _notes.Dispose();

    /// <summary>A configuration of the directory with these options, forced options and entries of files (name, options, forced options).</summary>
    private void Config(string directory, string options = "{}", string forced = "{}", params (string Name, string Options, string Forced)[] files)
        => _notes.Files.Config(directory, $$"""
            {
              "version": "{{Cfg.Version}}", "perms": { "inherit": true, "rwAllow": ["l"] }, "gitignore": false,
              "options": {{options}}, "forcedOptions": {{forced}},
              "files": [ {{string.Join(", ", files.Select(file =>
                  $$"""{ "name": "{{file.Name}}", "perms": { "inherit": true }, "options": {{file.Options}}, "forcedOptions": {{file.Forced}} }"""))}} ]
            }
            """);

    private static UserPreferences User(params (string Path, string Options)[] entries)
    {
        string text = "{ \"version\": \"1.0.0\", \"entries\": [ " + string.Join(", ",
            entries.Select(entry => $"{{ \"path\": \"{entry.Path}\", \"options\": {entry.Options} }}")) + " ] }";
        return UserPreferencesParser.Parse(text, Notes.Features.Preferences.PreferencesTexts.Default, 2048).Value!;
    }

    private ResolvedOptions Resolve(string virtualPath, UserPreferences? user = null, AddressBlock? address = null)
        => _resolver.Resolve(_notes.P(virtualPath), _notes.Files.IsDirectory(virtualPath) || virtualPath == "", user, address);

    private static AddressBlock Address(string virtualPath, string setting, JsonNode? value)
        => new(virtualPath, OptionsBlock.Empty with { Settings = new Dictionary<string, JsonNode?> { [setting] = value } });

    [Fact]
    public void What_nothing_sets_is_the_default()
    {
        ResolvedSetting zoom = Resolve("plan.md")[OptionSettings.Zoom];

        Assert.Equal((100, OptionSource.Default, true), (zoom.Value!.GetValue<int>(), zoom.Source, zoom.Automatic));
        Assert.Equal(EntryLock.None, Resolve("plan.md").Lock);
    }

    [Fact]
    public void An_option_of_a_directory_is_passed_on_to_everything_in_it_unless_something_closer_sets_it()
    {
        Config("", options: """{ "ordering": { "by": "size" } }""");
        Config("photos/2026", options: """{ "ordering": { "by": "created" } }""");

        Assert.Equal("size", Resolve("photos/a.jpg").OrderingBy);
        Assert.Equal("created", Resolve("photos/2026").OrderingBy);
        Assert.Equal("created", Resolve("photos/2026/b.jpg").OrderingBy);
        Assert.Equal("", Resolve("photos/a.jpg")[OptionSettings.OrderingBy].ConfigDirectory);
    }

    [Fact]
    public void The_order_of_the_layers_decides_before_how_close_a_block_is()
    {
        Config("", forced: """{ "theme": "light" }""", files: ("plan.md", """{ "zoom": 80, "autoSave": false }""", "{}"));

        ResolvedOptions options = Resolve("plan.md", User(("/", """{ "zoom": 150, "theme": "dark" }""")));

        // A user's preference for the root beats an option set on the very file, and a forced option beats both
        Assert.Equal((150, OptionSource.User), (options[OptionSettings.Zoom].Value!.GetValue<int>(), options[OptionSettings.Zoom].Source));
        Assert.Equal(OptionSource.Options, options[OptionSettings.AutoSave].Source);
        Assert.Equal(("light", OptionSource.Forced), (options[OptionSettings.Theme].Value!.GetValue<string>(), options[OptionSettings.Theme].Source));
    }

    [Fact]
    public void Inherit_false_ends_the_walk_of_its_own_layer_only()
    {
        Config("", options: """{ "zoom": 80 }""", forced: """{ "autoSave": false }""");
        Config("photos", options: """{ "inherit": false }""");

        ResolvedOptions options = Resolve("photos/a.jpg");

        Assert.Equal(OptionSource.Default, options[OptionSettings.Zoom].Source);
        Assert.Equal(OptionSource.Forced, options[OptionSettings.AutoSave].Source);
    }

    [Fact]
    public void An_option_of_the_entry_only_is_not_passed_on()
    {
        Config("", options: """{ "displayName": "Everything", "pinned": true }""");
        Config("photos", options: """{ "displayName": "Photos" }""");

        Assert.Equal("Photos", Resolve("photos").DisplayName);
        Assert.Null(Resolve("photos/a.jpg").DisplayName);
        Assert.False(Resolve("photos").Pinned);
        Assert.Equal("Everything", Resolve("").DisplayName);
    }

    [Fact]
    public void Null_is_automatic_and_stops_the_layers_after_it()
    {
        Config("", options: """{ "lock": "readonly", "displayName": "Root" }""");

        ResolvedOptions options = Resolve("", User(("/", """{ "lock": null, "displayName": null }""")));

        Assert.Equal(EntryLock.None, options.Lock);
        Assert.Equal((OptionSource.User, true), (options[OptionSettings.Lock].Source, options[OptionSettings.Lock].Automatic));
        Assert.Null(options.DisplayName);
    }

    [Fact]
    public void An_option_that_is_an_object_is_decided_property_by_property()
    {
        Config("", options: """{ "ordering": { "by": "modified", "direction": "desc" } }""");

        ResolvedOptions options = Resolve("photos", User(("/photos", """{ "ordering": { "direction": "asc" } }""")));

        Assert.Equal("modified", options.OrderingBy);
        Assert.False(options.OrderingDescending);
    }

    [Fact]
    public void The_address_counts_for_its_page_and_what_is_in_it_and_never_over_a_forced_option()
    {
        Config("photos", forced: """{ "zoom": 60 }""");
        AddressBlock locked = Address("photos", OptionSettings.Lock, "readonly");

        Assert.Equal(EntryLock.ReadOnly, Resolve("photos", address: locked).Lock);
        Assert.Equal(EntryLock.ReadOnly, Resolve("photos/2026/b.jpg", address: locked).Lock);
        Assert.Equal(EntryLock.None, Resolve("plan.md", address: locked).Lock);
        Assert.Equal(EntryLock.None, Resolve("", address: locked).Lock);
        Assert.Equal(60, Resolve("photos/a.jpg", address: Address("photos", OptionSettings.Zoom, 150))[OptionSettings.Zoom].Value!.GetValue<int>());
    }

    [Fact]
    public void Redirects_are_decided_keyword_by_keyword_and_only_in_their_own_directory()
    {
        Config("", options: """{ "redirects": { "cats": "/catPictures", "dogs": "/dogPictures", "fish": "/fishPictures" } }""",
            forced: """{ "redirects": { "fish": "/aquarium" } }""");

        IReadOnlyDictionary<string, ResolvedRedirect> redirects = _resolver.RedirectsOf(_notes.Root,
            User(("/", """{ "redirects": { "cats": "/mine", "dogs": null, "fish": "/mine" } }""")));

        Assert.Equal(("/mine", OptionSource.User), (redirects["CATS"].Redirect.To, redirects["cats"].Source));
        Assert.False(redirects.ContainsKey("dogs"));
        Assert.Equal(("/aquarium", OptionSource.Forced), (redirects["fish"].Redirect.To, redirects["fish"].Source));
        Assert.Empty(_resolver.RedirectsOf(_notes.P("photos"), null));
    }

    [Fact]
    public void An_invalid_configuration_sets_nothing()
    {
        Config("", options: """{ "zoom": 80 }""");
        _notes.Files.Config("photos", "{ broken");

        Assert.Equal(80, Resolve("photos/a.jpg")[OptionSettings.Zoom].Value!.GetValue<int>());
        Assert.Equal(OptionSource.Default, Resolve("photos/a.jpg")[OptionSettings.Lock].Source);
    }

    [Fact]
    public void The_address_names_options_ignoring_case_and_refuses_values_they_dont_take()
    {
        Dictionary<string, StringValues> query = new() { ["AutoSave"] = "false", ["ordering.BY"] = "size", ["edit"] = "", ["displayName"] = "x" };

        (OptionsBlock? block, string? error) = AddressOptions.Read(query, OptionTexts.Default);

        Assert.Null(error);
        Assert.Equal(["autoSave", "ordering.by"], block!.Settings.Keys.Order());
        Assert.NotNull(AddressOptions.Read(new Dictionary<string, StringValues> { ["zoom"] = "1000" }, OptionTexts.Default).Error);
        Assert.NotNull(AddressOptions.Read(new Dictionary<string, StringValues> { ["lock"] = "frozen" }, OptionTexts.Default).Error);
    }

    [Fact]
    public void Only_what_a_forced_option_sets_otherwise_clashes_with_the_address()
    {
        Config("", forced: """{ "lock": "readonly", "theme": null }""");
        IReadOnlyDictionary<string, JsonNode?> forced = _resolver.ForcedOf(_notes.P("plan.md"), isDirectory: false);

        OptionsBlock block = AddressOptions.Read(new Dictionary<string, StringValues>
            { ["lock"] = "readonly", ["theme"] = "dark", ["zoom"] = "150" }, OptionTexts.Default).Block!;

        Assert.Equal(["theme"], AddressOptions.AgainstForced(block, forced));
    }
}
