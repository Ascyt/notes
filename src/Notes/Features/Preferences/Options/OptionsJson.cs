using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Notes.Features.Preferences.Options;

/// <summary>A block of options written out as JSON again, as <see cref="OptionsParser"/> reads it.</summary>
public static class OptionsJson
{
    /// <summary>
    /// The block as an object: the options in the order of <see cref="OptionSettings.TopLevelNames"/>, those that are objects with their
    /// properties inside, and <c>inherit</c> first where it is false (or where <paramref name="writesInherit"/> says to write it always).
    /// </summary>
    /// <param name="withInherit">Whether <c>inherit</c> belongs in the object at all (not in an entry of a user's preferences, which has it next to it).</param>
    public static JsonObject ToJson(OptionsBlock block, bool withInherit = true, bool writesInherit = false)
    {
        JsonObject json = [];
        if (withInherit && (writesInherit || !block.Inherit))
            json[OptionSettings.InheritKey] = block.Inherit;

        foreach (string option in OptionSettings.TopLevelNames.Skip(1))
        {
            if (option == OptionSettings.Redirects)
            {
                if (block.Redirects.Count > 0)
                    json[option] = RedirectsToJson(block.Redirects);
                continue;
            }

            if (OptionSettings.Find(option) is not null)
            {
                if (block.TryGet(option, out JsonNode? value))
                    json[option] = value?.DeepClone();
                continue;
            }

            // An option that is an object: only the properties that are set
            JsonObject properties = [];
            foreach (OptionSetting setting in OptionSettings.PropertiesOf(option))
                if (block.TryGet(setting.Name, out JsonNode? value))
                    properties[setting.Property] = value?.DeepClone();
            if (properties.Count > 0)
                json[option] = properties;
        }

        return json;
    }

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The redirect as it is written into a configuration, on one line: <c>{ "to": "/docs", "listed": true }</c>.</summary>
    public static string TextOf(Redirect redirect)
        => RedirectToJson(redirect) is JsonObject json
            ? "{ " + string.Join(", ", json.Select(property => $"\"{property.Key}\": {property.Value!.ToJsonString(Readable)}")) + " }"
            : JsonSerializer.Serialize(redirect.To, Readable);

    private static JsonObject RedirectsToJson(IReadOnlyDictionary<string, Redirect?> redirects)
    {
        JsonObject json = [];
        foreach ((string shortName, Redirect? redirect) in redirects)
            json[shortName] = redirect is null ? null : RedirectToJson(redirect);
        return json;
    }

    /// <summary>The target alone where nothing else is set, else an object with what is.</summary>
    private static JsonNode RedirectToJson(Redirect redirect)
    {
        if (redirect is { Listed: false, Title: null, Pinned: false })
            return JsonValue.Create(redirect.To);

        JsonObject json = new() { ["to"] = redirect.To };
        if (redirect.Title is { } title)
            json["title"] = title;
        if (redirect.Listed)
            json["listed"] = true;
        if (redirect.Pinned)
            json["pinned"] = true;
        return json;
    }
}
