using System.Globalization;
using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Markdown.References;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Keywords;

/// <summary>Reads the text of a <c>.keywords.json</c> (docs/administration/keywords.md), as strictly as that of a configuration.</summary>
public static class KeywordsParser
{
    public const string IncludeFromKey = "includeFrom";
    public const string DefaultKey = "default";
    public const string KeywordsKey = "keywords";

    public const string InheritKey = "inherit";
    public const string PathKey = "path";
    public const string RecursiveKey = "recursive";
    public const string NamePrefixKey = "namePrefix";
    public const string TypeKey = "type";
    public const string TitleKey = "title";
    public const string IncludeWhitespaceKey = "includeWhitespace";
    public const string RequireExplicitTagKey = "requireExplicitTag";
    public const string ColorKey = "color";
    public const string EditorColorKey = "editorColor";
    public const string PreviewColorKey = "previewColor";
    public const string InplaceColorKey = "inplaceColor";

    /// <summary>The most keywords one entry may have.</summary>
    public const int MaxPerEntry = 1000;

    /// <summary>The most directories <c>includeFrom</c> may list.</summary>
    public const int MaxSources = 100;

    private static readonly string[] StyleKeys =
        [TypeKey, TitleKey, IncludeWhitespaceKey, RequireExplicitTagKey, ColorKey, EditorColorKey, PreviewColorKey, InplaceColorKey];

    /// <param name="maxPathBytes">
    /// The longest path a directory in <c>includeFrom</c> may have (<c>Config:Limits:MaxPathBytes</c>), which saving checks; null not to check it.
    /// </param>
    public static ParseResult<DirectoryKeywords> Parse(string text, ConfigTexts? texts = null, int? maxPathBytes = null)
    {
        ConfigProblems errors = new(texts);
        using JsonDocument? document = errors.Open(text);
        // (Everything can be left out but the version: without it, it can't be told which one the text is written for)
        if (document is null || errors.ReadObject(document.RootElement, "",
                [ConfigParser.VersionKey, IncludeFromKey, DefaultKey, KeywordsKey, ConfigParser.FilesKey], required: [ConfigParser.VersionKey]) is not { } root)
            return ParseResult<DirectoryKeywords>.Failed(errors);

        errors.CheckVersion(root);
        List<KeywordSource>? includeFrom = ParseSources(root, errors, maxPathBytes);
        KeywordDefault? common = ParseDefault(root, errors);
        IReadOnlyList<Keyword> own = ParseKeywords(root, "", errors);
        Dictionary<string, IReadOnlyList<Keyword>> ofFiles = new(StringComparer.OrdinalIgnoreCase);
        // (An entry may be of a file that is gone: it does nothing then)
        if (root.TryGetValue(ConfigParser.FilesKey, out JsonElement files))
            foreach ((string path, string? name, Dictionary<string, JsonElement> entry) in errors.ReadFiles(files, [ConfigParser.NameKey, KeywordsKey],
                         required: [ConfigParser.NameKey], existingFiles: null))
            {
                IReadOnlyList<Keyword> keywords = ParseKeywords(entry, path, errors);
                if (name is not null)
                    ofFiles[name] = keywords;
            }
        return errors.Count > 0 ? ParseResult<DirectoryKeywords>.Failed(errors)
            : ParseResult<DirectoryKeywords>.Ok(new DirectoryKeywords(includeFrom, common, own, ofFiles));
    }

    /// <summary>Reads the entry of a file as its page has it: without the name.</summary>
    public static ParseResult<IReadOnlyList<Keyword>> ParseFileBody(string text, ConfigTexts? texts = null)
    {
        ConfigProblems errors = new(texts);
        using JsonDocument? document = errors.Open(text);
        IReadOnlyList<Keyword> keywords = document is not null && errors.ReadObject(document.RootElement, "", [KeywordsKey], required: []) is { } root
            ? ParseKeywords(root, "", errors) : [];
        return errors.Count > 0 ? ParseResult<IReadOnlyList<Keyword>>.Failed(errors) : ParseResult<IReadOnlyList<Keyword>>.Ok(keywords);
    }

    /// <summary>The <c>keywords</c> of an object (the root, a file's entry); none where it has none.</summary>
    private static IReadOnlyList<Keyword> ParseKeywords(Dictionary<string, JsonElement> properties, string path, ConfigProblems errors)
    {
        if (!properties.TryGetValue(KeywordsKey, out JsonElement list))
            return [];
        string where = StrictJson.Join(path, KeywordsKey);
        List<Keyword> keywords = [];
        HashSet<(string, bool)> names = []; // (with the prefix from above and without it, they are two)
        foreach ((string at, JsonElement element) in ItemsOf(list, where, MaxPerEntry, errors))
        {
            if (errors.ReadObject(element, at, [ConfigParser.NameKey, InheritKey, .. StyleKeys], required: [ConfigParser.NameKey]) is not { } keyword)
                continue;
            bool inherit = ReadBoolean(keyword, InheritKey, at, errors) ?? true;
            KeywordStyle style = ParseStyle(keyword, at, errors);
            string nameAt = StrictJson.Join(at, ConfigParser.NameKey);
            if (keyword[ConfigParser.NameKey] is not { ValueKind: JsonValueKind.String } written || !KeywordNames.IsValid(written.GetString()!))
                errors.Add(errors.Texts.NotAKeyword(nameAt, KeywordNames.MaxLength));
            else if (!names.Add((written.GetString()!, inherit)))
                errors.Add(errors.Texts.KeywordTwice(nameAt, written.GetString()!));
            else
                keywords.Add(new Keyword(written.GetString()!, inherit, style));
        }
        return keywords;
    }

    private static List<KeywordSource>? ParseSources(Dictionary<string, JsonElement> root, ConfigProblems errors, int? maxPathBytes)
    {
        if (!root.TryGetValue(IncludeFromKey, out JsonElement list) || list.ValueKind == JsonValueKind.Null)
            return null;
        List<KeywordSource> sources = [];
        foreach ((string at, JsonElement element) in ItemsOf(list, IncludeFromKey, MaxSources, errors))
        {
            if (errors.ReadObject(element, at, [PathKey, RecursiveKey], required: [PathKey]) is not { } source)
                continue;
            bool recursive = ReadBoolean(source, RecursiveKey, at, errors) ?? false;
            if (source[PathKey] is { ValueKind: JsonValueKind.String } path && KeywordSources.IsPath(path.GetString()!, maxPathBytes))
                sources.Add(new KeywordSource(path.GetString()!, recursive));
            else
                errors.Add(errors.Texts.NotAKeywordSource(StrictJson.Join(at, PathKey)));
        }
        return sources;
    }

    private static KeywordDefault? ParseDefault(Dictionary<string, JsonElement> root, ConfigProblems errors)
    {
        if (!root.TryGetValue(DefaultKey, out JsonElement element) || element.ValueKind == JsonValueKind.Null
            || errors.ReadObject(element, DefaultKey, [RecursiveKey, NamePrefixKey, .. StyleKeys], required: []) is not { } properties)
            return null;

        string prefix = "";
        if (properties.TryGetValue(NamePrefixKey, out JsonElement written))
        {
            if (written.ValueKind == JsonValueKind.String && written.GetString() is { } text && (text == "" || KeywordNames.IsValid(text)))
                prefix = text;
            else
                errors.Add(errors.Texts.NotAKeywordPrefix(StrictJson.Join(DefaultKey, NamePrefixKey), KeywordNames.MaxLength));
        }
        return new KeywordDefault(ReadBoolean(properties, RecursiveKey, DefaultKey, errors) ?? false, prefix, ParseStyle(properties, DefaultKey, errors));
    }

    /// <summary>How a keyword is shown, or the references in a field of a list (<see cref="Lists.Fields.ListFieldReader"/>).</summary>
    /// <param name="typeAt">Where the type is, if it isn't a property of what is at the path.</param>
    internal static KeywordStyle ParseStyle(Dictionary<string, JsonElement> properties, string path, ConfigProblems errors, string? typeAt = null)
    {
        ReferenceType? type = null;
        if (properties.TryGetValue(TypeKey, out JsonElement typeValue))
        {
            if (typeValue.ValueKind == JsonValueKind.String && EntryReference.Types.TryGetValue(typeValue.GetString()!, out ReferenceType known))
                type = known;
            else
                errors.Add(errors.Texts.NotAKeywordType(typeAt ?? StrictJson.Join(path, TypeKey), EntryReference.Types.Keys));
        }

        Written<string?>? title = null;
        if (properties.TryGetValue(TitleKey, out JsonElement titleValue))
        {
            if (titleValue.ValueKind == JsonValueKind.Null)
                title = new Written<string?>(null);
            else if (titleValue.ValueKind == JsonValueKind.String && OptionsParser.IsTitle(titleValue.GetString()!, OptionsParser.MaxTitleLength))
                title = new Written<string?>(titleValue.GetString());
            else
                errors.Add(errors.Texts.NotATitle(StrictJson.Join(path, TitleKey), OptionsParser.MaxTitleLength));
        }

        // Short for the other three, each of which counts before it
        KeywordColor? color = null;
        if (properties.TryGetValue(ColorKey, out JsonElement colorValue) && (color = ColorOf(colorValue)) is null)
            errors.Add(errors.Texts.NotAColor(StrictJson.Join(path, ColorKey), orNull: false));

        KeywordColor? editorColor = color;
        if (properties.TryGetValue(EditorColorKey, out JsonElement editorValue) && (editorColor = ColorOf(editorValue)) is null)
            errors.Add(errors.Texts.NotAColor(StrictJson.Join(path, EditorColorKey), orNull: false));

        return new KeywordStyle
        {
            Type = type, Title = title, EditorColor = editorColor,
            PreviewColor = ReadColorOrNull(properties, PreviewColorKey, path, errors) ?? OfAll(color),
            InplaceColor = ReadColorOrNull(properties, InplaceColorKey, path, errors) ?? OfAll(color),
            IncludeWhitespace = ReadBoolean(properties, IncludeWhitespaceKey, path, errors),
            RequireExplicitTag = ReadBoolean(properties, RequireExplicitTagKey, path, errors)
        };
    }

    private static Written<KeywordColor?>? OfAll(KeywordColor? color) => color is null ? null : new Written<KeywordColor?>(color);

    /// <summary>A color that may be written as null, for that of the text around it. Null if it isn't written.</summary>
    private static Written<KeywordColor?>? ReadColorOrNull(Dictionary<string, JsonElement> properties, string key, string path, ConfigProblems errors)
    {
        if (!properties.TryGetValue(key, out JsonElement value))
            return null;
        KeywordColor? color = ColorOf(value);
        if (color is null && value.ValueKind != JsonValueKind.Null)
            errors.Add(errors.Texts.NotAColor(StrictJson.Join(path, key), orNull: true));
        return new Written<KeywordColor?>(color);
    }

    private static KeywordColor? ColorOf(JsonElement value)
        => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: 7 } text && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit)
            ? new KeywordColor(int.Parse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))
            : null;

    private static bool? ReadBoolean(Dictionary<string, JsonElement> properties, string key, string path, ConfigProblems errors)
    {
        if (!properties.TryGetValue(key, out JsonElement value))
            return null;
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return value.GetBoolean();
        errors.Add(errors.Texts.NotABoolean(StrictJson.Join(path, key)));
        return null;
    }

    /// <summary>The items of an array, each with where it is. One that is too long is reported, and has none.</summary>
    private static IEnumerable<(string At, JsonElement Item)> ItemsOf(JsonElement list, string where, int max, ConfigProblems errors)
    {
        if (list.ValueKind != JsonValueKind.Array)
            errors.Add(errors.Texts.NotAnArray(where));
        else if (list.GetArrayLength() > max)
            errors.Add(errors.Texts.TooManyItems(where, max));
        else
            return list.EnumerateArray().Select((item, index) => ($"{where}[{index}]", item));
        return [];
    }
}
