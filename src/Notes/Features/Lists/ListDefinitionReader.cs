using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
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
    public const string FieldsFromKey = "fieldsFrom";

    public const int MaxFields = 100;

    /// <summary>What the text says. Whether there is a list where it takes its fields from is another question (<see cref="ListDefinitionStore"/>).</summary>
    public ParseResult<WrittenDefinition> Read(string text)
    {
        MigrationResult migrated = migrator.Migrate(text);
        if (migrated.Error is not null)
            return ParseResult<WrittenDefinition>.Failed([migrated.Error]);
        // (Without a version it can't be told which one it is written for: that is said, not filled in)
        if (migrated.From != ConfigVersions.Zero)
            text = migrated.Text;

        ConfigProblems errors = new(configTexts);
        using JsonDocument? document = errors.Open(text);
        if (document is null)
            return ParseResult<WrittenDefinition>.Failed(errors);

        WrittenDefinition? written = null;
        if (errors.ReadObject(document.RootElement, "", [ConfigParser.VersionKey, FieldsKey, FieldsFromKey], required: [ConfigParser.VersionKey]) is { } root)
        {
            errors.CheckVersion(root);
            bool hasOwn = root.TryGetValue(FieldsKey, out JsonElement fields);
            if (hasOwn == root.TryGetValue(FieldsFromKey, out JsonElement from))
                errors.Add(texts.EitherFieldsOrFieldsFrom(FieldsKey, FieldsFromKey));
            else
                written = hasOwn ? new WrittenDefinition(new ListDefinition(ReadFields(fields, errors)), null) : new WrittenDefinition(null, ReadPath(from, errors));
        }
        return errors.Count == 0 ? ParseResult<WrittenDefinition>.Ok(written!) : ParseResult<WrittenDefinition>.Failed(errors);
    }

    private string? ReadPath(JsonElement element, ConfigProblems errors)
    {
        if (element.ValueKind == JsonValueKind.String && element.GetString() is { } path && KeywordSources.IsPath(path, ListFieldReader.MaxDirectoryBytes))
            return path;
        errors.Add(texts.NotADirectory(FieldsFromKey));
        return null;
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
