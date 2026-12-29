using System.Text;
using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;
using Semver;

namespace Notes.Features.Preferences.Users;

/// <summary>
/// Reads and checks a user's <c>preferences.json</c> (docs/development/user-input.md, Bodies), as strictly as a configuration: whether they are
/// enabled, the profile, and the options of each path with the rules of <see cref="OptionsParser"/>. Nothing in it is guessed at.
/// </summary>
public static class UserPreferencesParser
{
    /// <summary>The version of the format this app writes and reads (an older text goes through <see cref="UserPreferencesMigration"/> first).</summary>
    public static SemVersion CurrentVersion { get; } = new(3, 4, 0);

    /// <summary>The longest text that is read, in characters.</summary>
    public const int MaxLength = 1024 * 1024;

    /// <summary>The most paths one user may set options for.</summary>
    public const int MaxEntries = 10_000;

    /// <summary>The longest display name of a user, in characters.</summary>
    public const int MaxProfileNameLength = 64;

    public const string VersionKey = "version";
    public const string EnabledKey = "enabled";
    public const string ProfileKey = "profile";
    public const string EntriesKey = "entries";
    public const string DisplayNameKey = "displayName";
    public const string ColorKey = "color";
    public const string PathKey = "path";
    public const string OptionsKey = "options";

    /// <summary>The preferences the text holds, or what is wrong with it.</summary>
    /// <param name="maxPathBytes">The longest path of an entry, and of a redirect's target (<c>Config:Limits:MaxPathBytes</c>).</param>
    public static ParseResult<UserPreferences> Parse(string text, PreferencesTexts texts, int maxPathBytes)
    {
        List<string> errors = [];
        using JsonDocument? document = StrictJson.Open(text, MaxLength, texts, errors);
        if (document is null)
            return ParseResult<UserPreferences>.Failed(errors);

        Dictionary<string, JsonElement>? root = StrictJson.ReadObject(document.RootElement, "", [VersionKey, EnabledKey, ProfileKey, EntriesKey],
            [VersionKey], texts, errors);
        if (root is null)
            return ParseResult<UserPreferences>.Failed(errors);

        CheckVersion(root[VersionKey], texts, errors);
        bool enabled = true;
        if (root.TryGetValue(EnabledKey, out JsonElement enabledElement))
        {
            if (enabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                enabled = enabledElement.GetBoolean();
            else
                errors.Add(texts.NotABoolean(EnabledKey));
        }
        UserProfile? profile = root.TryGetValue(ProfileKey, out JsonElement profileElement)
            ? ParseProfile(profileElement, texts, errors)
            : UserProfile.None;
        List<PreferencesEntry> entries = root.TryGetValue(EntriesKey, out JsonElement entriesElement)
            ? ParseEntries(entriesElement, texts, errors, maxPathBytes)
            : [];

        return errors.Count > 0 || profile is null
            ? ParseResult<UserPreferences>.Failed(errors)
            : ParseResult<UserPreferences>.Ok(new UserPreferences(profile, entries, enabled));
    }

    /// <summary>
    /// The path an entry is written for (<c>/work/plan.md</c>), as <see cref="PreferencesEntry.Path"/> has it ("" for the root), or null if it
    /// isn't one: from the root, names that could be looked up, at most <paramref name="maxPathBytes"/>.
    /// </summary>
    public static string? PathOf(string written, int maxPathBytes)
    {
        if (!written.StartsWith('/') || Encoding.UTF8.GetByteCount(written) > maxPathBytes)
            return null;
        if (written == "/")
            return "";
        string path = written[1..];
        return path.Split('/').All(PathService.IsValid) ? path : null;
    }

    private static void CheckVersion(JsonElement element, PreferencesTexts texts, List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.String || !ConfigVersions.TryParse(element.GetString(), out SemVersion? version))
            errors.Add(texts.NotAVersion(VersionKey));
        else if (version.ComparePrecedenceTo(CurrentVersion) > 0)
            errors.Add(texts.VersionTooNew(version.ToString(), CurrentVersion.ToString()));
    }

    private static UserProfile? ParseProfile(JsonElement element, PreferencesTexts texts, List<string> errors)
    {
        Dictionary<string, JsonElement>? properties = StrictJson.ReadObject(element, ProfileKey, [DisplayNameKey, ColorKey], [], texts, errors);
        if (properties is null)
            return null;

        int before = errors.Count;
        string? displayName = null;
        if (properties.TryGetValue(DisplayNameKey, out JsonElement name) && name.ValueKind != JsonValueKind.Null)
        {
            if (name.ValueKind == JsonValueKind.String && OptionsParser.IsTitle(name.GetString()!, MaxProfileNameLength))
                displayName = name.GetString();
            else
                errors.Add(texts.NotAProfileName(StrictJson.Join(ProfileKey, DisplayNameKey), MaxProfileNameLength));
        }

        string? color = null;
        if (properties.TryGetValue(ColorKey, out JsonElement colorElement) && colorElement.ValueKind != JsonValueKind.Null)
        {
            if (colorElement.ValueKind == JsonValueKind.String && IsColor(colorElement.GetString()!))
                color = colorElement.GetString()!.ToLowerInvariant();
            else
                errors.Add(texts.NotAColor(StrictJson.Join(ProfileKey, ColorKey)));
        }

        return errors.Count > before ? null : new UserProfile(displayName, color);
    }

    /// <summary><c>#rrggbb</c>, in hexadecimal digits.</summary>
    public static bool IsColor(string text)
        => text.Length == 7 && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit);

    private static List<PreferencesEntry> ParseEntries(JsonElement element, PreferencesTexts texts, List<string> errors, int maxPathBytes)
    {
        List<PreferencesEntry> entries = [];
        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add(texts.NotAnArray(EntriesKey));
            return entries;
        }

        if (element.GetArrayLength() > MaxEntries)
        {
            errors.Add(texts.TooManyEntries(EntriesKey, MaxEntries));
            return entries;
        }

        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            string where = $"{EntriesKey}[{index++}]";
            if (ParseEntry(item, where, paths, texts, errors, maxPathBytes) is { } entry)
                entries.Add(entry);
        }

        return entries;
    }

    /// <summary>One entry: <c>{ "path": "/a", "inherit": false, "options": { … } }</c>, with <c>inherit</c> optional.</summary>
    private static PreferencesEntry? ParseEntry(JsonElement element, string where, HashSet<string> paths, PreferencesTexts texts,
        List<string> errors, int maxPathBytes)
    {
        Dictionary<string, JsonElement>? properties = StrictJson.ReadObject(element, where, [PathKey, OptionSettings.InheritKey, OptionsKey],
            [PathKey, OptionsKey], texts, errors);
        if (properties is null)
            return null;

        int before = errors.Count;
        string pathWhere = StrictJson.Join(where, PathKey);
        string? path = null;
        if (properties[PathKey].ValueKind != JsonValueKind.String)
            errors.Add(texts.NotAPath(pathWhere));
        else if (PathOf(properties[PathKey].GetString()!, int.MaxValue) is null)
            errors.Add(texts.NotAPath(pathWhere));
        else if ((path = PathOf(properties[PathKey].GetString()!, maxPathBytes)) is null)
            errors.Add(texts.PathTooLong(pathWhere));
        else if (!paths.Add(path))
            errors.Add(texts.PathTwice(pathWhere));

        bool inherit = true;
        if (properties.TryGetValue(OptionSettings.InheritKey, out JsonElement inheritElement))
        {
            if (inheritElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                inherit = inheritElement.GetBoolean();
            else
                errors.Add(texts.NotABoolean(StrictJson.Join(where, OptionSettings.InheritKey)));
        }

        // inherit is the entry's, next to its options (as the file writes it), so it isn't one of them
        string optionsWhere = StrictJson.Join(where, OptionsKey);
        JsonElement optionsElement = properties[OptionsKey];
        if (optionsElement.ValueKind == JsonValueKind.Object && optionsElement.TryGetProperty(OptionSettings.InheritKey, out _))
            errors.Add(texts.InheritOfEntry(StrictJson.Join(optionsWhere, OptionSettings.InheritKey), where));
        OptionsBlock? options = OptionsParser.Parse(optionsElement, optionsWhere, OptionsPlace.Directory, texts, errors, maxPathBytes);

        return errors.Count > before || path is null || options is null ? null : new PreferencesEntry(path, options with { Inherit = inherit });
    }
}
