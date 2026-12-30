using System.Text;
using System.Text.Json;
using Notes.Features.Keywords;
using Semver;

namespace Notes.Features.Configuration;

// The text of a .keywords.json, whose files are edited as those of a .config.json, and how the keywords get there out of a configuration from
// before they had a file of their own (2.5.0).
public static partial class ConfigText
{
    /// <summary>What <c>includeFrom</c> and <c>default</c> were called in a configuration.</summary>
    internal const string OldIncludeFromKey = "useKeywordsFrom";
    internal const string OldDefaultKey = "keywordDefault";

    /// <param name="OldKey">What it was called in a configuration.</param>
    /// <param name="Unset">Its value where nothing is set.</param>
    /// <param name="OldComment">What the app wrote above it in a configuration, a line each.</param>
    private sealed record KeywordsPart(string Key, string OldKey, string Unset, string[] OldComment);

    private static readonly KeywordsPart[] KeywordsParts =
    [
        new(KeywordsParser.IncludeFromKey, OldIncludeFromKey, "null",
        [
            "Whose keywords the files here and below can use: [{ \"path\": \"/people\", \"recursive\": true }]. null is as the folder above says;",
            "where none says anything, files can use the keywords of their own folder."
        ]),
        new(KeywordsParser.DefaultKey, OldDefaultKey, "null",
            ["What the keywords of what is in this folder have in common, such as { \"namePrefix\": \"@\", \"type\": \"link\" }."]),
        new(KeywordsParser.KeywordsKey, KeywordsParser.KeywordsKey, EmptyList,
        [
            "Names that Markdown files can mention this folder by: [{ \"name\": \"@team\" }].",
            "Next to its name, each can have: inherit, type (\"default\", \"link\", \"inplace\"), title, includeWhitespace, requireExplicitTag, color, editorColor, previewColor, inplaceColor."
        ])
    ];

    /// <summary>What a configuration had above <c>keywords</c> besides.</summary>
    private const string OldKeywordsOfFilesComment = "The entry of a file can have \"keywords\" too.";

    private const string EmptyList = "[]";

    /// <summary>The text of a <c>.keywords.json</c> that was never written: it sets nothing.</summary>
    public static string DefaultKeywords(SemVersion version) => KeywordsText(version, _ => null, _ => [], []);

    /// <summary>What the page of a single file starts with, where it has no keywords.</summary>
    public static string DefaultKeywordsFileBody() => $"{{\n    \"{KeywordsParser.KeywordsKey}\": {EmptyList}\n}}\n";

    /// <summary>
    /// The text of a <c>.keywords.json</c> with the entry of the file replaced by the body (<see cref="GetFileBody"/>, as edited); without
    /// keywords in it, the entry goes. Null if the text can't be edited.
    /// </summary>
    public static string? SetKeywordsFileBody(string text, string file, string body)
        => GetProperty(body, KeywordsParser.KeywordsKey) is { } keywords && !IsEmptyList(keywords) ? SetFileBody(WithFiles(text), file, body)
            : FileNames(text) is null ? text : RemoveFile(text, file);

    /// <param name="valueOf">The value of a part, its lines after the first indented for where it goes; null for one that isn't set.</param>
    /// <param name="ownComments">Lines (with their slashes) that go above a part.</param>
    /// <param name="files">The entries of <c>files</c>.</param>
    private static string KeywordsText(SemVersion version, Func<KeywordsPart, string?> valueOf, Func<KeywordsPart, IEnumerable<string>> ownComments,
        IReadOnlyList<string> files)
    {
        StringBuilder text = new();
        _ = text.Append("{\n    \"version\": \"")
            .Append(version).Append("\",\n");
        foreach (KeywordsPart part in KeywordsParts)
        {
            foreach (string line in ownComments(part))
                _ = text.Append("    ").Append(line).Append('\n');
            _ = text.Append("    \"").Append(part.Key).Append("\": ").Append(valueOf(part) ?? part.Unset).Append(",\n");
        }
        _ = text.Append("    \"files\": [");
        for (int i = 0; i < files.Count; i++)
            _ = text.Append("\n        ").Append(files[i]).Append(i < files.Count - 1 ? "," : "");
        return text.Append(files.Count > 0 ? "\n    ]\n}\n" : "]\n}\n").ToString();
    }

    /// <summary>
    /// The text of a <c>.keywords.json</c> without the keywords themselves, the directory's own and those of its files: what a copy of the
    /// directory has. A text that isn't valid JSON is left as it is: nothing in it counts.
    /// </summary>
    public static string WithoutKeywords(string text)
    {
        foreach (string key in new[] { KeywordsParser.KeywordsKey, ConfigParser.FilesKey })
            if (GetProperty(text, key) is not (null or EmptyList))
                text = SetProperty(text, key, EmptyList) ?? text;
        return text;
    }

    /// <summary>The text with an empty list of <c>files</c> if it has none (which it needn't), so that an entry can be put into it.</summary>
    internal static string WithFiles(string text)
        => GetProperty(text, ConfigParser.FilesKey) is null ? SetProperty(text, ConfigParser.FilesKey, EmptyList) ?? text : text;

    /// <summary>
    /// The text of a <c>.keywords.json</c> with the keywords of an entry (a list, as it is written): of the file, or of the directory itself
    /// (null). Null if the text can't be edited.
    /// </summary>
    public static string? SetKeywords(string text, string? file, string keywords)
        => file is null ? SetProperty(text, KeywordsParser.KeywordsKey, Indented(text, KeywordsParser.KeywordsKey, keywords))
            : SetFileProperty(WithFiles(text), file, KeywordsParser.KeywordsKey,
                Indented(GetFileBody(text, file) ?? "{}", KeywordsParser.KeywordsKey, keywords));

    /// <summary>The keywords of an entry as they are written in the text of a <c>.keywords.json</c>, or null if it has none.</summary>
    public static string? GetKeywords(string text, string? file)
        => (file is null ? text : GetFileBody(text, file)) is { } entry ? GetProperty(entry, KeywordsParser.KeywordsKey) : null;

    /// <summary>The value of a property of the object (JSON as it is written, comments in it included), or null if it has none.</summary>
    public static string? GetProperty(string objectText, string key)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(objectText);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isKey = reader.ValueTextEquals(key);
                _ = reader.Read();
                int start = (int)reader.TokenStartIndex;
                reader.Skip();
                if (isKey)
                    return Dedent(Encoding.UTF8.GetString(bytes[start..(int)reader.BytesConsumed]), IndentOfLine(bytes, start));
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }

    // ---- Out of a configuration that has the keywords in it

    /// <summary>
    /// The text of the <c>.keywords.json</c> with what the configuration (from before 2.6.0) says about keywords: each value is taken over as it
    /// is written, with the comments in it, and so are the comments above that aren't the app's. What isn't valid stays so. Null if there is
    /// nothing of either, or the text isn't valid JSON or its root isn't an object.
    /// </summary>
    public static string? SplitOffKeywords(string text, SemVersion version)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;

            Dictionary<KeywordsPart, string> values = [];
            Dictionary<KeywordsPart, List<string>> ownComments = [];
            List<string> files = [];
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                int start = (int)reader.TokenStartIndex;
                string key = reader.GetString()!;
                _ = reader.Read();
                if (KeywordsParts.FirstOrDefault(part => part.OldKey == key) is { } part)
                {
                    string value = TakeValue(bytes, ref reader, start, "    ");
                    if (value != part.Unset && !(part.Unset == EmptyList && IsEmptyList(value)))
                        values[part] = value;
                    string[] ofTheApp = [.. part.OldComment, OldKeywordsOfFilesComment];
                    List<string> own = [.. CommentAbove(bytes, start).Lines.Where(line => !StartsWithAny(line, ofTheApp))];
                    if (own.Count > 0)
                        ownComments[part] = own;
                }
                else if (key == ConfigParser.FilesKey && reader.TokenType == JsonTokenType.StartArray)
                {
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                        if (KeywordsOfEntry(bytes, ref reader) is { } entry)
                            files.Add(entry);
                }
                else
                    reader.Skip();
            }
            return values.Count == 0 && ownComments.Count == 0 && files.Count == 0 ? null
                : KeywordsText(version, part => values.GetValueOrDefault(part), part => ownComments.GetValueOrDefault(part) ?? [], files);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The entry of a file as the <c>.keywords.json</c> has it, or null if the one in the configuration has no keywords. The reader is at the
    /// start of that entry, and at its end after.
    /// </summary>
    private static string? KeywordsOfEntry(byte[] bytes, ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return null;
        }

        string? name = null, keywords = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            int start = (int)reader.TokenStartIndex;
            string key = reader.GetString()!;
            _ = reader.Read();
            string value = TakeValue(bytes, ref reader, start, "            ");
            if (key == ConfigParser.NameKey)
                name = value;
            else if (key == KeywordsParser.KeywordsKey && !IsEmptyList(value))
                keywords = value;
        }
        return name is null || keywords is null ? null
            : keywords.Contains('\n') ? $"{{\n            \"name\": {name},\n            \"keywords\": {keywords}\n        }}"
            : $"{{ \"name\": {name}, \"keywords\": {keywords} }}";
    }

    /// <summary>Whether it is a list with nothing in it, not even a comment.</summary>
    private static bool IsEmptyList(string value) => value is ['[', .. string inside, ']'] && string.IsNullOrWhiteSpace(inside);

    /// <summary>
    /// The text of the configuration (from before 2.6.0) without what it says about keywords, and without the comments above it. Null if the text
    /// isn't valid JSON, its root isn't an object, or something can't be taken out of it (a comment between it and its comma).
    /// </summary>
    public static string? RemoveKeywords(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        foreach (KeywordsPart part in KeywordsParts)
            if (PropertyStart(bytes, part.OldKey) is { } start)
            {
                (int from, int to, _) = CommentAbove(bytes, start);
                bytes = Replace(bytes, from, to, "");
            }
        if (RemoveProperties(Encoding.UTF8.GetString(bytes), [.. KeywordsParts.Select(part => part.OldKey)]) is not { } result)
            return null;

        // Each entry of files, from the last one, so that the others stay where they are
        bytes = Encoding.UTF8.GetBytes(result);
        foreach (EntrySpan entry in Enumerable.Reverse(Find(bytes)?.Entries ?? []))
        {
            string before = Encoding.UTF8.GetString(bytes[entry.Start..entry.End]);
            if (RemoveProperties(before, [KeywordsParser.KeywordsKey]) is not { } without)
                return null;
            if (without != before)
                bytes = Replace(bytes, entry.Start, entry.End, without);
        }
        result = Encoding.UTF8.GetString(bytes);
        return IsObject(result) ? result : null;
    }

    /// <summary>
    /// The text of the configuration (from before 2.5.0) with what 2.5.0 had about keywords added before <c>files</c>, with nothing set. Each is left as it is if it is there already. Unchanged without <c>files</c>.
    /// </summary>
    public static string? AddNoKeywords(string text)
    {
        string? result = text;
        foreach (KeywordsPart part in KeywordsParts)
            result = result is null ? null : InsertBeforeFiles(result, [part.OldKey], $"\"{part.OldKey}\": {part.Unset}");
        return result;
    }
}
