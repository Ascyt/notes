using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Lists;

/// <summary>
/// What the editor of a definition is given: the JSON Schema that completes, explains and checks what is typed, and the empty definition for
/// a directory that has none. The server doesn't depend on either: <see cref="ListDefinitionReader"/> is what decides.
/// </summary>
public sealed class ListDefinitionSchema(ListTexts texts, ConfigTexts configTexts)
{
    private string? _json;

    /// <summary>The schema, as JSON.</summary>
    public string Json => _json ??= JsonSerializer.Serialize(Build());

    /// <summary>A definition without fields, with fields in comments that together have all there is.</summary>
    public string EmptyDefinition()
    {
        StringBuilder text = new();
        _ = text.Append("{\n")
            .Append($"    \"{ConfigParser.VersionKey}\": \"{ListDefinitionVersions.Current}\",\n")
            .Append($"    // {texts.SchemaFields}\n")
            .Append($"    \"{ListDefinitionReader.FieldsKey}\": {{\n");
        AddField(text, texts.DefaultFieldName, isLast: false,
            (ListFieldReader.TypeKey, "DateOnly", texts.SchemaType + " " + string.Join(", ", ListFieldType.All.Select(type => $"\"{type.Name}\""))),
            (ListFieldReader.TitleKey, texts.DefaultFieldTitle, texts.SchemaTitle),
            (ListFieldReader.DescriptionKey, texts.DefaultFieldDescription, texts.SchemaDescription),
            (ListFieldReader.RequiredKey, false, texts.SchemaRequired),
            (ListFieldReader.ManyKey, false, texts.SchemaMany),
            (ListFieldReader.DefaultKey, "", texts.SchemaDefault),
            (ListFieldReader.RenamedFromKey, texts.DefaultFormerName, texts.SchemaRenamedFrom),
            (ListFieldReader.ColumnKey, true, texts.SchemaColumn),
            (ListFieldReader.FixedWidthPercentKey, 15, texts.SchemaFixedWidthPercent),
            (ListFieldReader.MinKey, "1900-01-01", texts.SchemaMin),
            (ListFieldReader.MaxKey, "2099-12-31", texts.SchemaMax));
        AddField(text, texts.DefaultChoiceName, isLast: false,
            (ListFieldReader.TypeKey, ListFieldType.Choice.Name, null),
            (ListFieldReader.ValuesKey, texts.DefaultChoiceValues, texts.SchemaValues));
        AddField(text, texts.DefaultReferenceName, isLast: true,
            (ListFieldReader.TypeKey, ListFieldType.Reference.Name, null),
            (ListFieldReader.ToKey, new[] { texts.DefaultReferenceDirectory }, texts.SchemaTo),
            (ListFieldReader.ReferenceTypeKey, "link", texts.SchemaReferenceType));
        return text.Append("    }\n}\n").ToString();
    }

    private static readonly JsonSerializerOptions AsTyped = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void AddField(StringBuilder text, string name, bool isLast, params (string Key, object Value, string? Comment)[] parts)
    {
        _ = text.Append($"        // \"{name}\": {{\n");
        foreach ((int index, (string key, object value, string? comment)) in parts.Index())
        {
            if (comment is not null)
                _ = text.Append($"        //     // {comment}\n");
            _ = text.Append($"        //     \"{key}\": {JsonSerializer.Serialize(value, AsTyped)}{(index == parts.Length - 1 ? "" : ",")}\n");
        }
        _ = text.Append(isLast ? "        // }\n" : "        // },\n");
    }

    private Dictionary<string, object> Build()
    {
        // (A choice needs more than its type)
        Dictionary<string, object> onlyType = TypeOf(ListFieldType.All.Where(type => type != ListFieldType.Choice));
        string[] written = ["string", "number", "boolean"];
        Dictionary<string, object> field = new()
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new[] { ListFieldReader.TypeKey },
            ["properties"] = new Dictionary<string, object>
            {
                [ListFieldReader.TypeKey] = TypeOf(ListFieldType.All),
                [ListFieldReader.TitleKey] = Text(texts.SchemaTitle, OptionsParser.MaxTitleLength),
                [ListFieldReader.DescriptionKey] = Text(texts.SchemaDescription, ListFieldReader.MaxDescriptionLength),
                [ListFieldReader.RequiredKey] = Switch(texts.SchemaRequired),
                [ListFieldReader.ManyKey] = Switch(texts.SchemaMany),
                [ListFieldReader.DefaultKey] = new Dictionary<string, object>
                {
                    ["type"] = written.Append("array").ToArray(),
                    ["items"] = new Dictionary<string, object> { ["type"] = written },
                    ["description"] = texts.SchemaDefault
                },
                [ListFieldReader.RenamedFromKey] = Text(texts.SchemaRenamedFrom, WrittenFields.MostInName),
                [ListFieldReader.ColumnKey] = Switch(texts.SchemaColumn),
                [ListFieldReader.FixedWidthPercentKey] = new Dictionary<string, object>
                {
                    ["type"] = "number", ["exclusiveMinimum"] = 0, ["maximum"] = 100, ["description"] = texts.SchemaFixedWidthPercent
                },
                [ListFieldReader.MinKey] = Limit(texts.SchemaMin),
                [ListFieldReader.MaxKey] = Limit(texts.SchemaMax),
                [ListFieldReader.ValuesKey] = ListOfTexts(texts.SchemaValues, ListFieldReader.MaxValues),
                [ListFieldReader.ToKey] = ListOfTexts(texts.SchemaTo, ListFieldReader.MaxDirectories),
                [ListFieldReader.ReferenceTypeKey] = ReferenceType()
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
                    ["additionalProperties"] = new Dictionary<string, object> { ["anyOf"] = new object[] { onlyType, field } }
                }
            }
        };
    }

    private Dictionary<string, object> TypeOf(IEnumerable<ListFieldType> types) => new()
    {
        ["description"] = texts.SchemaType,
        ["enum"] = types.Select(type => type.Name).ToArray(),
        ["enumDescriptions"] = types.Select(DescriptionOf).ToArray()
    };

    private string DescriptionOf(ListFieldType type) => type.Name switch
    {
        "line" => texts.SchemaTypeLine,
        "text" => texts.SchemaTypeText,
        "string" => texts.SchemaTypeString,
        "char" => texts.SchemaTypeChar,
        "choice" => texts.SchemaTypeChoice,
        "sbyte" => WholeNumber<sbyte>(),
        "short" => WholeNumber<short>(),
        "int" => WholeNumber<int>(),
        "long" => WholeNumber<long>(),
        "byte" => WholeNumber<byte>(),
        "ushort" => WholeNumber<ushort>(),
        "uint" => WholeNumber<uint>(),
        "ulong" => WholeNumber<ulong>(),
        "decimal" => texts.SchemaTypeDecimal,
        "double" => texts.SchemaTypeFloatingPoint(15),
        "float" => texts.SchemaTypeFloatingPoint(6),
        "bool" => texts.SchemaTypeBool,
        "DateOnly" => texts.SchemaTypeDateOnly,
        "DateTime" => texts.SchemaTypeDateTime,
        "reference" => texts.SchemaTypeReference,
        _ => ""
    };

    private string WholeNumber<T>() where T : IMinMaxValue<T>, IFormattable
        => texts.SchemaTypeWholeNumber(T.MinValue.ToString("N0", CultureInfo.InvariantCulture), T.MaxValue.ToString("N0", CultureInfo.InvariantCulture));

    /// <summary>A type, or what a keyword can have of it (<see cref="KeywordsSchema"/>).</summary>
    private Dictionary<string, object> ReferenceType()
    {
        Dictionary<string, object> properties = KeywordsSchema.Style(configTexts)
            .Where(property => ListFieldReader.ReferenceStyleKeys.Contains(property.Key)).ToDictionary();
        object type = properties[KeywordsParser.TypeKey];
        properties[KeywordsParser.TitleKey] = new Dictionary<string, object>(
            (Dictionary<string, object>)properties[KeywordsParser.TitleKey]) { ["description"] = texts.SchemaReferenceTitle };
        return new()
        {
            ["description"] = texts.SchemaReferenceType,
            ["anyOf"] = new[] { type, new Dictionary<string, object> { ["type"] = "object", ["additionalProperties"] = false, ["properties"] = properties } }
        };
    }

    private static Dictionary<string, object> Text(string description, int maxLength)
        => new() { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = maxLength, ["description"] = description };

    private static Dictionary<string, object> Limit(string description)
        => new() { ["type"] = new[] { "string", "number" }, ["description"] = description };

    private static Dictionary<string, object> ListOfTexts(string description, int maxItems) => new()
    {
        ["type"] = "array", ["description"] = description, ["minItems"] = 1, ["maxItems"] = maxItems, ["uniqueItems"] = true,
        ["items"] = new Dictionary<string, object> { ["type"] = "string", ["minLength"] = 1 }
    };

    private static Dictionary<string, object> Switch(string description)
        => new() { ["type"] = "boolean", ["description"] = description };
}
