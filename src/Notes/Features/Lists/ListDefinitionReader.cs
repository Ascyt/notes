using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists;

/// <summary>
/// Reads and checks the text of a <c>.listdef.json</c> (docs/administration/lists.md), as strictly as a configuration: nothing that is wrong
/// is guessed away. A text of an older version is brought up to date first, in memory.
/// </summary>
public sealed class ListDefinitionReader(ListDefinitionMigrator migrator, ConfigTexts configTexts, ListTexts texts)
{
    public const string FieldsKey = "fields";

    public const int MaxFields = 100;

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

        ListFieldReader reader = new(configTexts, texts, errors);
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
            else if (reader.Read(property.Name, property.Value, where) is { } field)
                fields.Add(field);
        }
        // (Otherwise it couldn't be told which of the two the items mean)
        HashSet<string> formerNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (ListField field in fields)
            if (field.RenamedFrom is { } former)
            {
                string where = StrictJson.Join(StrictJson.Join(FieldsKey, field.Name), ListFieldReader.RenamedFromKey);
                if (names.Contains(former))
                    errors.Add(texts.RenamedFromAField(where, former));
                else if (!formerNames.Add(former))
                    errors.Add(texts.RenamedFromTheSame(where, former));
            }
        // (With a little room, as binary fractions don't add up exactly)
        if (fields.Where(field => field.IsColumn).Sum(field => field.FixedWidthPercent ?? 0) > 100.001)
            errors.Add(texts.WidthsAboveAll(FieldsKey, ListFieldReader.FixedWidthPercentKey));
        return fields;
    }
}
