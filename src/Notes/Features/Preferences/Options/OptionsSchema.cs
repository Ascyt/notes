namespace Notes.Features.Preferences.Options;

/// <summary>
/// The JSON Schema of a block of options, which the editors use to complete, explain and check what is typed. The server doesn't depend on it:
/// <see cref="OptionsParser"/> is what decides (and what it accepts is what this describes).
/// </summary>
public static class OptionsSchema
{
    /// <summary>What the list of what can be in a block of the place is called.</summary>
    public static string DescriptionOf(OptionsPlace place) => "options-" + place.ToString().ToLowerInvariant();

    /// <summary>The schema of a block of the place, as objects to be serialized.</summary>
    /// <param name="description">What the block is (shown on its name).</param>
    public static Dictionary<string, object> Of(OptionsPlace place, OptionTexts texts, string description)
    {
        Dictionary<string, object> properties = new()
        {
            [OptionSettings.InheritKey] = Described(new() { ["type"] = "boolean" }, texts, OptionSettings.InheritKey)
        };

        foreach (string option in OptionSettings.TopLevelNames.Skip(1))
        {
            if (option == OptionSettings.Redirects)
            {
                if (place == OptionsPlace.Directory)
                    properties[option] = Redirects(texts);
                continue;
            }

            if (OptionSettings.Find(option) is { } setting)
            {
                if (place != OptionsPlace.Local || setting.Locally)
                    properties[option] = Setting(setting, texts);
                continue;
            }

            IReadOnlyList<OptionSetting> inner = OptionSettings.PropertiesOf(option);
            if (place == OptionsPlace.Local && inner.Any(setting => !setting.Locally))
                continue;
            properties[option] = Described(new()
            {
                ["type"] = new[] { "object", "null" },
                ["additionalProperties"] = false,
                ["properties"] = inner.ToDictionary(setting => setting.Property, setting => (object)Setting(setting, texts))
            }, texts, option);
        }

        return new Dictionary<string, object>
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["description"] = description,
            ["properties"] = properties
        };
    }

    private static Dictionary<string, object> Setting(OptionSetting setting, OptionTexts texts)
    {
        Dictionary<string, object> schema = setting.Type switch
        {
            OptionValueType.Boolean => new() { ["type"] = new[] { "boolean", "null" } },
            OptionValueType.Choice when setting.TakesFields => new()
            {
                ["anyOf"] = new object[]
                {
                    new Dictionary<string, object> { ["enum"] = setting.Choices.Cast<object?>().Append(null).ToArray() },
                    new Dictionary<string, object> { ["type"] = "string", ["pattern"] = $"^{OptionSetting.FieldPrefix}\\p{{L}}[\\p{{L}}\\p{{M}}\\p{{Nd}}_-]*$" }
                }
            },
            OptionValueType.Choice => new() { ["enum"] = setting.Choices.Cast<object?>().Append(null).ToArray() },
            OptionValueType.Number => new()
            {
                ["type"] = new[] { "integer", "null" }, ["minimum"] = setting.Min, ["maximum"] = setting.Max, ["multipleOf"] = setting.Step
            },
            OptionValueType.Title => new()
                { ["type"] = new[] { "string", "null" }, ["minLength"] = 1, ["maxLength"] = OptionsParser.MaxTitleLength },
            _ => new() { ["type"] = new[] { "string", "null" }, ["minLength"] = 1 }
        };
        _ = Described(schema, texts, setting.Name);
        if (!setting.IsImplemented)
            schema["description"] = texts.NotImplementedYet + " " + schema["description"];
        return schema;
    }

    private static Dictionary<string, object> Redirects(OptionTexts texts)
    {
        Dictionary<string, object> target = new() { ["type"] = "string", ["minLength"] = 1, ["description"] = texts.RedirectTo };
        return Described(new()
        {
            ["type"] = "object",
            ["maxProperties"] = RedirectTargets.MaxPerBlock,
            ["additionalProperties"] = new Dictionary<string, object>
            {
                ["oneOf"] = new object[]
                {
                    target,
                    new Dictionary<string, object> { ["type"] = "null" },
                    new Dictionary<string, object>
                    {
                        ["type"] = "object",
                        ["additionalProperties"] = false,
                        ["required"] = new[] { "to" },
                        ["properties"] = new Dictionary<string, object>
                        {
                            ["to"] = target,
                            ["title"] = new Dictionary<string, object>
                            {
                                ["type"] = new[] { "string", "null" }, ["minLength"] = 1, ["maxLength"] = OptionsParser.MaxTitleLength,
                                ["description"] = texts.RedirectTitle
                            },
                            ["listed"] = new Dictionary<string, object> { ["type"] = "boolean", ["description"] = texts.RedirectListed },
                            ["pinned"] = new Dictionary<string, object> { ["type"] = "boolean", ["description"] = texts.RedirectPinned }
                        }
                    }
                }
            }
        }, texts, OptionSettings.Redirects);
    }

    /// <summary>The schema with what the option does and which values it takes as its description.</summary>
    private static Dictionary<string, object> Described(Dictionary<string, object> schema, OptionTexts texts, string option)
    {
        string values = texts.Values(option);
        schema["description"] = values == "" ? texts.Description(option) : texts.Description(option) + " " + values;
        return schema;
    }
}
