using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Fields;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Lists;

/// <summary>
/// Reads and checks the text of a <c>.listdef.json</c> (docs/administration/lists.md), as strictly as a configuration: nothing that is wrong
/// is guessed away. A text of an older version is brought up to date first, in memory.
/// </summary>
public sealed class ListDefinitionReader(ListDefinitionMigrator migrator, ConfigTexts configTexts, ListTexts texts)
{
    public const string FieldsKey = "fields";
    public const string TypeKey = "type";
    public const string TitleKey = "title";
    public const string DescriptionKey = "description";
    public const string RequiredKey = "required";
    public const string ManyKey = "many";
    public const string DefaultKey = "default";
    public const string ColumnKey = "column";

    public const int MaxFields = 100;
    public const int MaxDescriptionLength = 1000;

    private static readonly string[] FieldKeys = [TypeKey, TitleKey, DescriptionKey, RequiredKey, ManyKey, DefaultKey, ColumnKey];

    public ParseResult<ListDefinition> Read(string text)
    {
        MigrationResult migrated = migrator.Migrate(text);
        if (migrated.Error is not null)
            return ParseResult<ListDefinition>.Failed([migrated.Error]);
        // (Without a version it can't be told which one it is written for: that is said, not filled in)
        if (migrated.From != ConfigVersions.Zero)
            text = migrated.Text;

        ConfigProblems errors = new(configTexts);
        using JsonDocument? document = errors.Open(text);
        if (document is null)
            return ParseResult<ListDefinition>.Failed(errors);

        string[] keys = [ConfigParser.VersionKey, FieldsKey];
        List<ListField> fields = [];
        if (errors.ReadObject(document.RootElement, "", keys, required: keys) is { } root)
        {
            errors.CheckVersion(root);
            fields = ReadFields(root[FieldsKey], errors);
        }
        return errors.Count == 0 ? ParseResult<ListDefinition>.Ok(new ListDefinition(fields)) : ParseResult<ListDefinition>.Failed(errors);
    }

    private List<ListField> ReadFields(JsonElement element, ConfigProblems errors)
    {
        List<ListField> fields = [];
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add(configTexts.NotAnObject(FieldsKey));
            return fields;
        }

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            // (What comes after as many isn't even looked at: a text full of mistakes would get as many messages)
            if (names.Count >= MaxFields)
            {
                errors.Add(texts.TooManyFields(FieldsKey, MaxFields));
                break;
            }
            string where = StrictJson.Join(FieldsKey, property.Name);
            if (!WrittenFields.IsName(property.Name))
                errors.Add(texts.NotAFieldName(where, WrittenFields.MostInName));
            else if (!names.Add(property.Name))
                errors.Add(texts.FieldTwice(where));
            else if (ReadField(property.Name, property.Value, where, errors) is { } field)
                fields.Add(field);
        }
        return fields;
    }

    /// <summary>The field, or null (and why is reported) if anything about it is wrong.</summary>
    private ListField? ReadField(string name, JsonElement element, string where, ConfigProblems errors)
    {
        // "phone": "line" is the same as "phone": { "type": "line" }
        if (element.ValueKind == JsonValueKind.String)
            return ReadType(element, where, errors) is { } onlyType ? new ListField(name, onlyType) { IsColumn = onlyType.IsColumnByDefault } : null;
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add(texts.NotAField(where));
            return null;
        }

        int before = errors.Count;
        if (errors.ReadObject(element, where, FieldKeys, required: [TypeKey]) is not { } properties
            || ReadType(properties[TypeKey], StrictJson.Join(where, TypeKey), errors) is not { } type)
            return null;
        ListField field = new(name, type)
        {
            Title = ReadText(properties, TitleKey, where, text => OptionsParser.IsTitle(text, OptionsParser.MaxTitleLength),
                at => texts.NotATitle(at, OptionsParser.MaxTitleLength), errors),
            Description = ReadText(properties, DescriptionKey, where, text => OptionsParser.IsTitle(text, MaxDescriptionLength),
                at => texts.NotATitle(at, MaxDescriptionLength), errors),
            IsRequired = ReadBoolean(properties, RequiredKey, where, errors) ?? false,
            IsMany = ReadBoolean(properties, ManyKey, where, errors) ?? false,
            IsColumn = ReadBoolean(properties, ColumnKey, where, errors) ?? type.IsColumnByDefault
        };
        field = field with { Defaults = ReadDefaults(properties, field, where, errors) };
        return errors.Count == before ? field : null;
    }

    private ListFieldType? ReadType(JsonElement element, string where, ConfigProblems errors)
    {
        ListFieldType? type = element.ValueKind != JsonValueKind.String ? null
            : ListFieldType.All.FirstOrDefault(known => element.ValueEquals(known.Name));
        if (type is null)
            errors.Add(texts.NotAType(where, ListFieldType.All.Select(known => known.Name)));
        return type;
    }

    private static string? ReadText(Dictionary<string, JsonElement> properties, string key, string where, Func<string, bool> isAllowed,
        Func<string, string> problem, ConfigProblems errors)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (element.ValueKind == JsonValueKind.String && element.GetString() is { } text && isAllowed(text))
            return text;
        errors.Add(problem(StrictJson.Join(where, key)));
        return null;
    }

    private bool? ReadBoolean(Dictionary<string, JsonElement> properties, string key, string where, ConfigProblems errors)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return element.GetBoolean();
        errors.Add(configTexts.NotABoolean(StrictJson.Join(where, key)));
        return null;
    }

    private List<string> ReadDefaults(Dictionary<string, JsonElement> properties, ListField field, string where, ConfigProblems errors)
    {
        List<string> defaults = [];
        if (!properties.TryGetValue(DefaultKey, out JsonElement element))
            return defaults;
        where = StrictJson.Join(where, DefaultKey);
        if (element.ValueKind == JsonValueKind.Array && field.IsMany)
        {
            int index = 0;
            foreach (JsonElement value in element.EnumerateArray())
                Add(value, $"{where}[{index++}]");
        }
        else
            Add(element, where);
        return defaults;

        void Add(JsonElement value, string at)
        {
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } text)
                errors.Add(element.ValueKind == JsonValueKind.Array && !field.IsMany ? texts.OnlyOneDefault(at) : configTexts.NotAString(at));
            else if (!field.Type.TakesLongerValues && text.AsSpan().ContainsAny('\r', '\n'))
                errors.Add(texts.DefaultHasSeveralLines(at, field.Type.Name));
            // (An empty one is an empty field, as without a default)
            else if (!string.IsNullOrWhiteSpace(text))
            {
                text = text.ReplaceLineEndings("\n").Trim();
                if (FieldValue.IsReadBack(field.Name, text, field.Type.TakesLongerValues))
                    defaults.Add(text);
                else
                    errors.Add(texts.DefaultCantBeWritten(at));
            }
        }
    }
}
