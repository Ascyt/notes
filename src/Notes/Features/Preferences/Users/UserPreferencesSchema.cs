using System.Text.Json;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences.Users;

/// <summary>
/// The JSON Schema of a user's <c>preferences.json</c>, which the editor of all preferences completes, explains and checks what is typed with.
/// <see cref="UserPreferencesParser"/> is what decides.
/// </summary>
public static class UserPreferencesSchema
{
    /// <summary>What the list of what can be in it is called.</summary>
    public const string Description = "preferences";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    /// <summary>The schema, as text.</summary>
    public static string Of(PreferencesTexts texts)
    {
        // An entry has inherit next to its options, not in them
        Dictionary<string, object> options = OptionsSchema.Of(OptionsPlace.Directory, texts, texts.SchemaEntryOptions);
        _ = ((Dictionary<string, object>)options["properties"]).Remove(OptionSettings.InheritKey);

        Dictionary<string, object> schema = new()
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new[] { UserPreferencesParser.VersionKey },
            ["description"] = texts.SchemaPreferences,
            ["properties"] = new Dictionary<string, object>
            {
                [UserPreferencesParser.VersionKey] = new Dictionary<string, object>
                {
                    ["type"] = "string", ["pattern"] = @"^\d+\.\d+\.\d+$", ["description"] = texts.SchemaVersion
                },
                [UserPreferencesParser.EnabledKey] = new Dictionary<string, object>
                {
                    ["type"] = "boolean", ["description"] = texts.SchemaEnabled
                },
                [UserPreferencesParser.ProfileKey] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["description"] = texts.SchemaProfile,
                    ["properties"] = new Dictionary<string, object>
                    {
                        [UserPreferencesParser.DisplayNameKey] = new Dictionary<string, object>
                        {
                            ["type"] = new[] { "string", "null" }, ["minLength"] = 1, ["maxLength"] = UserPreferencesParser.MaxProfileNameLength,
                            ["description"] = texts.SchemaDisplayName
                        },
                        [UserPreferencesParser.ColorKey] = new Dictionary<string, object>
                        {
                            ["type"] = new[] { "string", "null" }, ["pattern"] = "^#[0-9a-fA-F]{6}$", ["description"] = texts.SchemaColor
                        }
                    }
                },
                [UserPreferencesParser.EntriesKey] = new Dictionary<string, object>
                {
                    ["type"] = "array",
                    ["maxItems"] = UserPreferencesParser.MaxEntries,
                    ["description"] = texts.SchemaEntries,
                    ["items"] = new Dictionary<string, object>
                    {
                        ["type"] = "object",
                        ["additionalProperties"] = false,
                        ["required"] = new[] { UserPreferencesParser.PathKey, UserPreferencesParser.OptionsKey },
                        ["properties"] = new Dictionary<string, object>
                        {
                            [UserPreferencesParser.PathKey] = new Dictionary<string, object>
                            {
                                ["type"] = "string", ["pattern"] = "^/", ["description"] = texts.SchemaPath
                            },
                            [OptionSettings.InheritKey] = new Dictionary<string, object>
                            {
                                ["type"] = "boolean", ["description"] = texts.Description(OptionSettings.InheritKey)
                            },
                            [UserPreferencesParser.OptionsKey] = options
                        }
                    }
                }
            }
        };
        return JsonSerializer.Serialize(schema, Options);
    }
}
