using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Primitives;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences.Resolution;

/// <summary>
/// The options a URL sets for its page (docs/preferences/layers.md, URL parameters): each parameter named like a setting that the address may
/// set (case is ignored), with a value written as in JSON without quotes.
/// </summary>
public static class AddressOptions
{
    /// <summary>
    /// The block the query sets (<c>{}</c> where it sets none), or what is wrong with a value. Parameters that aren't options are left alone.
    /// </summary>
    public static (OptionsBlock? Block, string? Error) Read(IEnumerable<KeyValuePair<string, StringValues>> query, OptionTexts texts)
    {
        Dictionary<string, JsonNode?> settings = new(StringComparer.Ordinal);
        foreach ((string name, StringValues values) in query)
        {
            if (OptionSettings.FindIgnoringCase(name) is not { InAddress: true } setting)
                continue;

            JsonNode? value = OptionsParser.ValueOfParameter(values.ToString());
            using JsonDocument document = JsonDocument.Parse(value?.ToJsonString() ?? "null");
            if (OptionsParser.CheckValue(setting, document.RootElement, name, texts) is { } error)
                return (null, error);
            settings[setting.Name] = value;
        }

        return settings.Count == 0 ? (OptionsBlock.Empty, null) : (OptionsBlock.Empty with { Settings = settings }, null);
    }

    /// <summary>
    /// The settings of the block that the forced options set otherwise: a forced value is the only one the address may give (the same value,
    /// which changes nothing, is fine, so that a shared link still works where it is forced already).
    /// </summary>
    public static IEnumerable<string> AgainstForced(OptionsBlock block, IReadOnlyDictionary<string, JsonNode?> forced)
        => block.Settings.Where(setting => forced.TryGetValue(setting.Key, out JsonNode? value) && !JsonNode.DeepEquals(value, setting.Value))
            .Select(setting => setting.Key);
}
