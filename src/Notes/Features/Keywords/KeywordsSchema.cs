using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Markdown.References;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Keywords;

/// <summary>The schemas of the parts of a <c>.keywords.json</c>, and of how a keyword is shown, which the definition of a list has too (<see cref="Lists.ListDefinitionSchema"/>).</summary>
public static class KeywordsSchema
{
    /// <summary>That of one of the parts that the dialog edits, as JSON.</summary>
    public static string OfPart(string key, ConfigTexts texts) => JsonSerializer.Serialize(key switch
    {
        KeywordsParser.KeywordsKey => Keywords(texts),
        KeywordsParser.DefaultKey => Default(texts),
        _ => IncludeFrom(texts)
    });

    /// <summary>What the list of what can be in the part is called.</summary>
    public static string DescriptionOfPart(string key) => "keywords-part-" + key;

    public static Dictionary<string, object> Keywords(ConfigTexts texts)
    {
        Dictionary<string, object> properties = WithStyle(new()
        {
            [ConfigParser.NameKey] = Name(texts.SchemaKeywordName),
            [KeywordsParser.InheritKey] = Boolean(texts.SchemaKeywordInherit)
        }, texts);
        return ListOf(properties, ConfigParser.NameKey, KeywordsParser.MaxPerEntry, "array", texts.SchemaKeywords);
    }

    public static Dictionary<string, object> IncludeFrom(ConfigTexts texts)
        => ListOf(new()
        {
            [KeywordsParser.PathKey] = new Dictionary<string, object> { ["type"] = "string", ["description"] = texts.SchemaKeywordSourcePath },
            [KeywordsParser.RecursiveKey] = Boolean(texts.SchemaKeywordSourceRecursive)
        }, KeywordsParser.PathKey, KeywordsParser.MaxSources, new[] { "array", "null" }, texts.SchemaIncludeFrom);

    public static Dictionary<string, object> Default(ConfigTexts texts)
    {
        Dictionary<string, object> properties = WithStyle(new()
        {
            [KeywordsParser.NamePrefixKey] = Name(texts.SchemaKeywordNamePrefix),
            [KeywordsParser.RecursiveKey] = Boolean(texts.SchemaKeywordDefaultRecursive)
        }, texts);
        return new()
        {
            ["type"] = new[] { "object", "null" }, ["description"] = texts.SchemaKeywordDefault, ["additionalProperties"] = false, ["properties"] = properties
        };
    }

    /// <summary>The properties, and after them what says how a keyword is shown: the order they are documented in (<see cref="DocumentedProperty"/>).</summary>
    private static Dictionary<string, object> WithStyle(Dictionary<string, object> properties, ConfigTexts texts)
        => properties.Concat(Style(texts)).ToDictionary();

    /// <summary>What says how a keyword is shown.</summary>
    public static Dictionary<string, object> Style(ConfigTexts texts) => new()
    {
        [KeywordsParser.TypeKey] = new Dictionary<string, object> { ["enum"] = EntryReference.Types.Keys.ToArray(), ["description"] = texts.SchemaKeywordType },
        [KeywordsParser.TitleKey] = new Dictionary<string, object>
        {
            ["type"] = new[] { "string", "null" }, ["minLength"] = 1, ["maxLength"] = OptionsParser.MaxTitleLength, ["description"] = texts.SchemaKeywordTitle
        },
        [KeywordsParser.IncludeWhitespaceKey] = Boolean(texts.SchemaKeywordIncludeWhitespace),
        [KeywordsParser.RequireExplicitTagKey] = Boolean(texts.SchemaKeywordRequireExplicitTag),
        [KeywordsParser.ColorKey] = Color("string", texts.SchemaKeywordColor),
        [KeywordsParser.EditorColorKey] = Color("string", texts.SchemaKeywordEditorColor),
        [KeywordsParser.PreviewColorKey] = Color(new[] { "string", "null" }, texts.SchemaKeywordPreviewColor),
        [KeywordsParser.InplaceColorKey] = Color(new[] { "string", "null" }, texts.SchemaKeywordInplaceColor)
    };

    private static Dictionary<string, object> ListOf(Dictionary<string, object> properties, string required, int max, object type, string description)
        => new()
        {
            ["type"] = type, ["description"] = description, ["maxItems"] = max,
            ["items"] = new Dictionary<string, object>
            {
                ["type"] = "object", ["additionalProperties"] = false, ["required"] = new[] { required }, ["properties"] = properties
            }
        };

    // (Which characters it may have, and that it isn't empty, is checked when it is saved: the editor starts with an empty one, JsonSkeleton)
    private static Dictionary<string, object> Name(string description)
        => new() { ["type"] = "string", ["maxLength"] = KeywordNames.MaxLength, ["description"] = description };

    private static Dictionary<string, object> Boolean(string description) => new() { ["type"] = "boolean", ["description"] = description };

    private static Dictionary<string, object> Color(object type, string description)
        => new() { ["type"] = type, ["pattern"] = "^#[0-9A-Fa-f]{6}$", ["description"] = description };
}
