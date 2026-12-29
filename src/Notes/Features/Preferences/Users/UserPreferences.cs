using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences.Users;

// What a user's preferences are is specified in docs/preferences/layers.md (A user's preferences). Keep the two in step.

/// <summary>About the user themselves, shown to others.</summary>
/// <param name="DisplayName">Shown in place of the user name, or null for the user name.</param>
/// <param name="Color">Their color, <c>#rrggbb</c>, or null for one picked from their id.</param>
public sealed record UserProfile(string? DisplayName, string? Color)
{
    public static UserProfile None { get; } = new(null, null);
}

/// <summary>The options a user set for one path, which need not exist.</summary>
/// <param name="Path">From the root, without a <c>/</c> at either end ("" for the root), as written (case is ignored when it is compared).</param>
public sealed record PreferencesEntry(string Path, OptionsBlock Options);

/// <summary>The valid content of a user's <c>preferences.json</c>.</summary>
/// <param name="enabled">Whether the entries count (docs/preferences/editing.md, Disabling preferences).</param>
public sealed class UserPreferences(UserProfile profile, IReadOnlyList<PreferencesEntry> entries, bool enabled = true)
{
    /// <summary>What a user who never set anything has.</summary>
    public static UserPreferences None { get; } = new(UserProfile.None, []);

    private readonly Dictionary<string, PreferencesEntry> _byPath = entries.ToDictionary(entry => entry.Path, StringComparer.OrdinalIgnoreCase);

    // (Asked for every entry of a listing, so made only once)
    private readonly Lazy<UserPreferences> _countingWhileDisabled = new(() => new UserPreferences(profile, [.. entries.Select(WhileDisabled)], enabled: false));

    public UserProfile Profile { get; } = profile;

    public bool Enabled { get; } = enabled;

    /// <summary>The preferences that options are decided with: all of them, or while they are disabled only what counts even then.</summary>
    public UserPreferences Counting => Enabled ? this : _countingWhileDisabled.Value;

    /// <summary>The entries, in the order they are written.</summary>
    public IReadOnlyList<PreferencesEntry> Entries { get; } = entries;

    /// <summary>The options set for the path (as <see cref="PreferencesEntry.Path"/>), or null if there is no entry for it.</summary>
    public OptionsBlock? OptionsOf(string path) => _byPath.GetValueOrDefault(path)?.Options;

    /// <summary>The entry with only the settings that count while preferences are disabled. It still ends the walk where it did, for those.</summary>
    private static PreferencesEntry WhileDisabled(PreferencesEntry entry)
        => entry with
        {
            Options = new OptionsBlock(entry.Options.Inherit,
                entry.Options.Settings.Where(setting => OptionSettings.Find(setting.Key) is { CountsWhileDisabled: true }).ToDictionary(StringComparer.Ordinal),
                OptionsBlock.Empty.Redirects)
        };
}
