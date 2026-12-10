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

    private static JsonObject RedirectsToJson(IReadOnlyDictionary<string, Redirect?> redirects)
    {
        JsonObject json = [];
        foreach ((string keyword, Redirect? redirect) in redirects)
            json[keyword] = redirect switch
            {
                null => null,
                { Listed: false } => redirect.To,
                _ => new JsonObject { ["to"] = redirect.To, ["listed"] = true }
            };
        return json;
    }
}
