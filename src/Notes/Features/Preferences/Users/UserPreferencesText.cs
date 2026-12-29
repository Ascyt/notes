using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences.Users;

/// <summary>A user's preferences written out as the text of <c>preferences.json</c>, as <see cref="UserPreferencesParser"/> reads it.</summary>
public static class UserPreferencesText
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        IndentSize = 4,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// The text of the preferences: whether they are enabled and every setting of the profile, even where that is the default (so that the file
    /// says what can be set), and each entry with the options it sets.
    /// </summary>
    public static string Of(UserPreferences preferences)
    {
        JsonArray entries = [];
        foreach (PreferencesEntry entry in preferences.Entries)
        {
            JsonObject item = new() { [UserPreferencesParser.PathKey] = "/" + entry.Path };
            if (!entry.Options.Inherit)
                item[OptionSettings.InheritKey] = false;
            item[UserPreferencesParser.OptionsKey] = OptionsJson.ToJson(entry.Options, withInherit: false);
            entries.Add(item);
        }

        JsonObject root = new()
        {
            [UserPreferencesParser.VersionKey] = UserPreferencesParser.CurrentVersion.ToString(),
            [UserPreferencesParser.EnabledKey] = preferences.Enabled,
            [UserPreferencesParser.ProfileKey] = new JsonObject
            {
                [UserPreferencesParser.DisplayNameKey] = preferences.Profile.DisplayName,
                [UserPreferencesParser.ColorKey] = preferences.Profile.Color
            },
            [UserPreferencesParser.EntriesKey] = entries
        };
        return root.ToJsonString(WriteOptions).ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>The preferences with the options of the path set to the block, or its entry removed for a block that says nothing.</summary>
    public static UserPreferences WithEntry(UserPreferences preferences, string path, OptionsBlock options)
    {
        List<PreferencesEntry> entries = [.. preferences.Entries];
        int index = entries.FindIndex(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
        if (options.IsEmpty)
        {
            if (index >= 0)
                entries.RemoveAt(index);
        }
        else if (index >= 0)
            entries[index] = entries[index] with { Options = options };
        else
            entries.Add(new PreferencesEntry(path, options));
        return new UserPreferences(preferences.Profile, entries, preferences.Enabled);
    }
}
