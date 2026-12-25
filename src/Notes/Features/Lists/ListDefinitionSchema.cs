using System.Text;
using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Markdown.Fields;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Lists;

/// <summary>
/// What the editor of a definition is given: the JSON Schema that completes, explains and checks what is typed, and the empty definition for
/// a directory that has none. The server doesn't depend on either: <see cref="ListDefinitionReader"/> is what decides.
/// </summary>
public sealed class ListDefinitionSchema(ListTexts texts)
{
    private string? _json;

    /// <summary>The schema, as JSON.</summary>
    public string Json => _json ??= JsonSerializer.Serialize(Build());

    /// <summary>A definition without fields, with a field in comments that has all there is.</summary>
    public string EmptyDefinition()
    {
        (string Key, string Value, string Comment)[] parts =
        [
            (ListDefinitionReader.TypeKey, $"\"{ListFieldType.Line.Name}\"",
                texts.SchemaType + " " + string.Join(", ", ListFieldType.All.Select(type => $"\"{type.Name}\""))),
            (ListDefinitionReader.TitleKey, JsonSerializer.Serialize(texts.DefaultFieldTitle), texts.SchemaTitle),
            (ListDefinitionReader.DescriptionKey, JsonSerializer.Serialize(texts.DefaultFieldDescription), texts.SchemaDescription),
            (ListDefinitionReader.RequiredKey, "false", texts.SchemaRequired),
            (ListDefinitionReader.ManyKey, "false", texts.SchemaMany),
            (ListDefinitionReader.DefaultKey, "\"\"", texts.SchemaDefault),
            (ListDefinitionReader.ColumnKey, "true", texts.SchemaColumn)
        ];
        StringBuilder text = new();
        _ = text.Append("{\n")
            .Append($"    \"{ConfigParser.VersionKey}\": \"{ListDefinitionVersions.Current}\",\n")
            .Append($"    // {texts.SchemaFields}\n")
            .Append($"    \"{ListDefinitionReader.FieldsKey}\": {{\n")
            .Append($"        // \"{texts.DefaultFieldName}\": {{\n");
        foreach ((string key, string value, string comment) in parts)
            _ = text.Append($"        //     // {comment}\n")
                .Append($"        //     \"{key}\": {value}{(key == parts[^1].Key ? "" : ",")}\n");
        return text.Append("        // }\n    }\n}\n").ToString();
    }

    private Dictionary<string, object> Build()
    {
        Dictionary<string, object> type = new()
        {
            ["description"] = texts.SchemaType,
            ["enum"] = ListFieldType.All.Select(known => known.Name).ToArray(),
            ["enumDescriptions"] = ListFieldType.All.Select(DescriptionOf).ToArray()
        };
        Dictionary<string, object> field = new()
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new[] { ListDefinitionReader.TypeKey },
            ["properties"] = new Dictionary<string, object>
            {
                [ListDefinitionReader.TypeKey] = type,
                [ListDefinitionReader.TitleKey] = Text(texts.SchemaTitle, OptionsParser.MaxTitleLength),
                [ListDefinitionReader.DescriptionKey] = Text(texts.SchemaDescription, ListDefinitionReader.MaxDescriptionLength),
                [ListDefinitionReader.RequiredKey] = Switch(texts.SchemaRequired),
                [ListDefinitionReader.ManyKey] = Switch(texts.SchemaMany),
                [ListDefinitionReader.DefaultKey] = new Dictionary<string, object>
                {
                    ["type"] = new[] { "string", "array" },
                    ["items"] = new Dictionary<string, object> { ["type"] = "string" },
                    ["description"] = texts.SchemaDefault
                },
                [ListDefinitionReader.ColumnKey] = Switch(texts.SchemaColumn)
            }
        };
        return new()
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new[] { ConfigParser.VersionKey, ListDefinitionReader.FieldsKey },
            ["properties"] = new Dictionary<string, object>
            {
                [ConfigParser.VersionKey] = new Dictionary<string, object>
                {
                    ["type"] = "string",
                    ["description"] = texts.SchemaVersion,
                    ["default"] = ListDefinitionVersions.Current.ToString()
                },
                [ListDefinitionReader.FieldsKey] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["description"] = texts.SchemaFields,
                    ["maxProperties"] = ListDefinitionReader.MaxFields,
                    ["propertyNames"] = new Dictionary<string, object> { ["maxLength"] = WrittenFields.MostInName },
                    ["additionalProperties"] = new Dictionary<string, object> { ["anyOf"] = new object[] { type, field } }
                }
            }
        };
    }

    private string DescriptionOf(ListFieldType type)
        => type == ListFieldType.Line ? texts.SchemaTypeLine : texts.SchemaTypeText;

    private static Dictionary<string, object> Text(string description, int maxLength)
        => new() { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = maxLength, ["description"] = description };

    private static Dictionary<string, object> Switch(string description)
        => new() { ["type"] = "boolean", ["description"] = description };
}
