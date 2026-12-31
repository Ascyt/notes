using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Lists;

/// <summary>
/// What the editor of a definition is given: the JSON Schema that completes, explains and checks what is typed, and the definitions
/// that a directory without one is offered. The server doesn't depend on either: <see cref="ListDefinitionReader"/> is what decides.
/// </summary>
public sealed class ListDefinitionSchema(ListTexts texts, ConfigTexts configTexts)
{
    /// <summary>What the list of what can be in it is called.</summary>
    public const string Description = "listdef";

    private string? _json;

    /// <summary>The schema, as JSON.</summary>
    public string Json => _json ??= JsonSerializer.Serialize(Build());

    /// <summary>A definition without fields.</summary>
    public static string EmptyDefinition()
        => $"{{\n    \"{ConfigParser.VersionKey}\": \"{ListDefinitionVersions.Current}\",\n    \"{ListDefinitionReader.FieldsKey}\": {{\n    }}\n}}\n";

    /// <summary>A definition with the fields of the list that the directory is in.</summary>
    public static string DefinitionFromAbove => DefinitionFrom("..");

    /// <summary>A definition with the fields of the list at the path, which isn't checked here.</summary>
    public static string DefinitionFrom(string path)
        => $"{{\n    \"{ConfigParser.VersionKey}\": \"{ListDefinitionVersions.Current}\",\n    \"{ListDefinitionReader.FieldsFromKey}\": {JsonSerializer.Serialize(path, Readable)}\n}}\n";

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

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
                [ListFieldReader.OverflowKey] = new Dictionary<string, object>
                {
                    ["enum"] = ListFieldReader.Overflows.Keys.ToArray(),
                    ["enumDescriptions"] = ListFieldReader.Overflows.Values.Select(texts.SchemaOverflowValue).ToArray(),
                    ["description"] = texts.SchemaOverflow
                },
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
            ["required"] = new[] { ConfigParser.VersionKey },
            ["oneOf"] = new[] { ListDefinitionReader.FieldsKey, ListDefinitionReader.FieldsFromKey }
                .Select(key => new Dictionary<string, object> { ["required"] = new[] { key } }).ToArray(),
            ["properties"] = new Dictionary<string, object>
            {
                [ConfigParser.VersionKey] = new Dictionary<string, object>
                {
                    ["type"] = "string",
                    ["description"] = texts.SchemaVersion,
                    ["default"] = ListDefinitionVersions.Current.ToString()
                },
                [ListDefinitionReader.FieldsFromKey] = Text(texts.SchemaFieldsFrom, ListFieldReader.MaxDirectoryBytes),
                [ListDefinitionReader.FieldsKey] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["description"] = texts.SchemaFields,
                    ["maxProperties"] = ListDefinitionReader.MaxFields,
                    ["propertyNames"] = new Dictionary<string, object> { ["maxLength"] = WrittenFields.MostInName },
                    ["additionalProperties"] = new Dictionary<string, object>
                    {
                        ["description"] = texts.SchemaField, ["anyOf"] = new object[] { onlyType, field }
                    }
                }
            }
        };
    }

    /// <summary>One of the types, or a list of them.</summary>
    private Dictionary<string, object> TypeOf(IEnumerable<ListFieldType> types)
    {
        Dictionary<string, object> one = new()
        {
            ["enum"] = types.Select(type => type.Name).ToArray(),
            ["enumDescriptions"] = types.Select(DescriptionOf).ToArray()
        };
        return new()
        {
            ["description"] = texts.SchemaType,
            ["anyOf"] = new[] { one, new() { ["type"] = "array", ["minItems"] = 1, ["uniqueItems"] = true, ["items"] = one } }
        };
    }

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
