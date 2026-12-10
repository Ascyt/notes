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
public sealed class UserPreferences(UserProfile profile, IReadOnlyList<PreferencesEntry> entries)
{
    /// <summary>What a user who never set anything has.</summary>
    public static UserPreferences None { get; } = new(UserProfile.None, []);

    private readonly Dictionary<string, PreferencesEntry> _byPath = entries.ToDictionary(entry => entry.Path, StringComparer.OrdinalIgnoreCase);

    public UserProfile Profile { get; } = profile;

    /// <summary>The entries, in the order they are written.</summary>
    public IReadOnlyList<PreferencesEntry> Entries { get; } = entries;

    /// <summary>The options set for the path (as <see cref="PreferencesEntry.Path"/>), or null if there is no entry for it.</summary>
    public OptionsBlock? OptionsOf(string path) => _byPath.GetValueOrDefault(path)?.Options;
}
