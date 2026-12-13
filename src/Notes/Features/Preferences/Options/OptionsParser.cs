using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.Helpers;

namespace Notes.Features.Preferences.Options;

/// <summary>Where a block of options is, which says what it may set (docs/preferences/options.md, Where each can be set).</summary>
public enum OptionsPlace
{
    /// <summary>A directory's configuration (<c>options</c>, <c>forcedOptions</c>), or a user's preferences for a path: everything.</summary>
    Directory,

    /// <summary>The entry of a file in its directory's configuration: everything but <c>redirects</c>.</summary>
    File,

    /// <summary>Local preferences: only what the page applies itself.</summary>
    Local
}

/// <summary>
/// Reads and checks a block of options (docs/preferences/options.md, Values): <c>inherit</c>, and each option with a value it may have. Strict,
/// as the configuration is: an unknown or repeated property, a value of the wrong type, and an option the place can't have are errors.
/// </summary>
public static class OptionsParser
{
    /// <summary>The longest display name, in characters.</summary>
    public const int MaxDisplayNameLength = 255;

    /// <summary>
    /// The block the element is, or null (with what is wrong added to <paramref name="errors"/>).
    /// </summary>
    /// <param name="where">Where the block is (<c>options</c>, <c>files[2].forcedOptions</c>), which every error starts with.</param>
    /// <param name="maxPathBytes">The longest path a redirect may lead to, or null not to check it (where it isn't known).</param>
    public static OptionsBlock? Parse(JsonElement element, string where, OptionsPlace place, OptionTexts texts, List<string> errors,
        int? maxPathBytes = null)
    {
        Dictionary<string, JsonElement>? properties = StrictJson.ReadObject(element, where, OptionSettings.TopLevelNames, [], texts, errors);
        if (properties is null)
            return null;

        int before = errors.Count;
        bool inherit = true;
        Dictionary<string, JsonNode?> settings = new(StringComparer.Ordinal);
        Dictionary<string, Redirect?> redirects = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, JsonElement value) in properties)
        {
            string path = StrictJson.Join(where, name);
            if (name == OptionSettings.InheritKey)
            {
                if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    inherit = value.GetBoolean();
                else
                    errors.Add(texts.NotABoolean(path));
            }
            else if (name == OptionSettings.Redirects)
            {
                if (place != OptionsPlace.Directory)
                    errors.Add(texts.NotHere(path));
                else
                    ParseRedirects(value, path, redirects, texts, errors, maxPathBytes);
            }
            else if (OptionSettings.Find(name) is { } setting)
                ParseSetting(setting, value, path, place, settings, texts, errors);
            else
                ParseObjectOption(name, value, path, place, settings, texts, errors);
        }

        return errors.Count > before ? null : new OptionsBlock(inherit, settings, redirects);
    }

    /// <summary>
    /// What is wrong with the value of the setting (<paramref name="where"/> first), or null if it may have it. Null (automatic) every setting
    /// may have.
    /// </summary>
    public static string? CheckValue(OptionSetting setting, JsonElement value, string where, OptionTexts texts)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return null;
        return setting.Type switch
        {
            OptionValueType.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : texts.NotABooleanOrNull(where),
            OptionValueType.Choice => value.ValueKind == JsonValueKind.String && setting.Choices.Contains(value.GetString())
                ? null : texts.NotOneOf(where, setting.Choices),
            OptionValueType.Number => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number >= setting.Min
                                      && number <= setting.Max && (number - setting.Min) % setting.Step == 0
                ? null : texts.NotANumberInSteps(where, setting.Min, setting.Max, setting.Step),
            OptionValueType.DisplayName => value.ValueKind == JsonValueKind.String && IsDisplayName(value.GetString()!, MaxDisplayNameLength)
                ? null : texts.NotADisplayName(where, MaxDisplayNameLength),
            OptionValueType.NameFormat => value.ValueKind == JsonValueKind.String && NewNameFormat.IsValid(value.GetString()!)
                ? null : texts.NotANameFormat(where),
            _ => throw new InvalidOperationException($"Unknown type {setting.Type}.")
        };
    }

    /// <summary>
    /// Whether the text may be shown in place of a name: not longer than <paramref name="maxLength"/> characters, something other than spaces,
    /// and no control or invisible formatting characters (as names of new entries, see <see cref="NewNames.IsInvisibleOrControl"/>).
    /// </summary>
    public static bool IsDisplayName(string text, int maxLength)
        => text.Length <= maxLength && !string.IsNullOrWhiteSpace(text) && !text.Any(NewNames.IsInvisibleOrControl) && IsWhole(text);

    /// <summary>Whether the text has no half characters (lone surrogates), which can't be shown.</summary>
    private static bool IsWhole(string text)
    {
        try
        {
            _ = text.Normalize();
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void ParseSetting(OptionSetting setting, JsonElement value, string where, OptionsPlace place,
        Dictionary<string, JsonNode?> settings, OptionTexts texts, List<string> errors)
    {
        if (place == OptionsPlace.Local && !setting.Locally)
        {
            errors.Add(texts.NotHere(where));
            return;
        }

        if (CheckValue(setting, value, where, texts) is { } error)
            errors.Add(error);
        else
            settings[setting.Name] = JsonNode.Parse(value.GetRawText());
    }

    /// <summary>An option that is an object (<c>ordering</c>): each property is a setting of its own; null sets all of them to automatic.</summary>
    private static void ParseObjectOption(string option, JsonElement value, string where, OptionsPlace place,
        Dictionary<string, JsonNode?> settings, OptionTexts texts, List<string> errors)
    {
        IReadOnlyList<OptionSetting> properties = OptionSettings.PropertiesOf(option);
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (place == OptionsPlace.Local && properties.Any(setting => !setting.Locally))
                errors.Add(texts.NotHere(where));
            else
                foreach (OptionSetting setting in properties)
                    settings[setting.Name] = null;
            return;
        }

        Dictionary<string, JsonElement>? found = StrictJson.ReadObject(value, where, [.. properties.Select(setting => setting.Property)], [],
            texts, errors);
        if (found is null)
            return;
        foreach (OptionSetting setting in properties)
            if (found.TryGetValue(setting.Property, out JsonElement propertyValue))
                ParseSetting(setting, propertyValue, StrictJson.Join(where, setting.Property), place, settings, texts, errors);
    }

    /// <summary>
    /// The keywords of <c>redirects</c>: each a target, <c>{ "to": target, "displayName": text, "listed": bool, "pinned": bool }</c>, or null.
    /// </summary>
    private static void ParseRedirects(JsonElement value, string where, Dictionary<string, Redirect?> redirects, OptionTexts texts,
        List<string> errors, int? maxPathBytes)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            errors.Add(texts.NotAnObject(where));
            return;
        }

        int count = 0;
        foreach (JsonProperty property in value.EnumerateObject())
        {
            string path = StrictJson.Join(where, property.Name);
            if (++count > RedirectTargets.MaxPerBlock)
            {
                errors.Add(texts.TooManyRedirects(where, RedirectTargets.MaxPerBlock));
                return;
            }

            if (!RedirectTargets.IsKeyword(property.Name))
                errors.Add(texts.NotARedirectKeyword(path));
            else if (redirects.ContainsKey(property.Name))
                errors.Add(texts.RedirectKeywordTwice(path));
            else if (property.Value.ValueKind == JsonValueKind.Null)
                redirects[property.Name] = null;
            else if (ParseRedirect(property.Value, path, texts, errors, maxPathBytes) is { } redirect)
                redirects[property.Name] = redirect;
            else
                // (Taken, so that the same keyword again isn't also reported as twice)
                redirects[property.Name] = null;
        }
    }

    private static Redirect? ParseRedirect(JsonElement value, string where, OptionTexts texts, List<string> errors, int? maxPathBytes)
    {
        const string to = "to";
        const string displayName = "displayName";
        const string listed = "listed";
        const string pinned = "pinned";
        JsonElement target = value;
        bool isListed = false;
        bool isPinned = false;
        string? shownName = null;
        if (value.ValueKind == JsonValueKind.Object)
        {
            Dictionary<string, JsonElement>? properties = StrictJson.ReadObject(value, where, [to, displayName, listed, pinned], [to], texts, errors);
            if (properties is null)
                return null;
            target = properties[to];
            if (!ReadFlag(properties, listed, where, texts, errors, out isListed)
                || !ReadFlag(properties, pinned, where, texts, errors, out isPinned))
                return null;
            // (Null: the keyword)
            if (properties.TryGetValue(displayName, out JsonElement nameValue) && nameValue.ValueKind != JsonValueKind.Null)
            {
                if (nameValue.ValueKind != JsonValueKind.String || !IsDisplayName(nameValue.GetString()!, MaxDisplayNameLength))
                {
                    errors.Add(texts.NotADisplayName(StrictJson.Join(where, displayName), MaxDisplayNameLength));
                    return null;
                }
                shownName = nameValue.GetString();
            }
            where = StrictJson.Join(where, to);
        }

        if (target.ValueKind != JsonValueKind.String)
        {
            errors.Add(texts.NotARedirect(where));
            return null;
        }

        string text = target.GetString()!;
        if (RedirectTargets.KindOf(text, maxPathBytes) is null)
        {
            errors.Add(maxPathBytes is not null && RedirectTargets.KindOf(text) is not null and not RedirectTargetKind.OtherSite
                ? texts.TargetPathTooLong(where)
                : texts.NotARedirectTarget(where, RedirectTargets.MaxExternalLength));
            return null;
        }

        return new Redirect(text, isListed, shownName, isPinned);
    }

    /// <summary>Reads a property that is true or false (false where it isn't there). False, with an error added, if it is anything else.</summary>
    private static bool ReadFlag(Dictionary<string, JsonElement> properties, string name, string where, OptionTexts texts, List<string> errors,
        out bool flag)
    {
        flag = false;
        if (!properties.TryGetValue(name, out JsonElement value))
            return true;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            errors.Add(texts.NotABoolean(StrictJson.Join(where, name)));
            return false;
        }
        flag = value.GetBoolean();
        return true;
    }

    /// <summary>
    /// The value of a URL parameter (docs/preferences/layers.md, URL parameters) as JSON: written as in JSON without quotes, so <c>true</c>,
    /// <c>false</c>, <c>null</c> and numbers are what they are, and anything else is a string.
    /// </summary>
    public static JsonNode? ValueOfParameter(string text)
    {
        if (text is "true" or "false")
            return JsonValue.Create(text == "true");
        if (text == "null")
            return null;
        if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number))
            return JsonValue.Create(number);
        return JsonValue.Create(text);
    }
}
