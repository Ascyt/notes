using System.Text;
using System.Text.Json;
using Notes.Features.Keywords;
using Semver;

namespace Notes.Features.Configuration;

// The parts of a .keywords.json as they are edited (Keywords/Editing): each a text of its own, which is empty where nothing is set.
public static partial class ConfigText
{
    /// <summary>Whether the text is that of a <c>.keywords.json</c> of the version whose parts can be read and changed.</summary>
    public static bool HasKeywordsParts(string text, SemVersion version)
        => IsObject(text) && GetProperty(text, ConfigParser.VersionKey) == Quote(version.ToString());

    /// <summary>A part as it is written, or "" where it sets nothing.</summary>
    /// <param name="file">The file whose keywords are asked for, or null for a part of the directory.</param>
    public static string GetKeywordsPart(string text, string? file, string key)
    {
        string? value = file is null ? GetProperty(text, key) : GetKeywords(text, file);
        return value is null || value == UnsetValueOf(key) || (key == KeywordsParser.KeywordsKey && IsEmptyList(value)) ? "" : value;
    }

    /// <summary>
    /// The text with the part set to the value (JSON as it is written; "" sets nothing). Nothing else changes, but for the entry of a file that
    /// has no keywords any more, which goes. Null if the text can't be edited.
    /// </summary>
    public static string? SetKeywordsPart(string text, string? file, string key, string value)
    {
        if (value != "")
            return key == KeywordsParser.KeywordsKey ? SetKeywords(text, file, value) : SetProperty(text, key, Indented(text, key, value));
        if (file is not null)
            return GetKeywords(text, file) is null ? text : RemoveFile(text, file);
        return GetProperty(text, key) is null ? text : SetProperty(text, key, UnsetValueOf(key));
    }

    private static string UnsetValueOf(string key) => KeywordsParts.Single(part => part.Key == key).Unset;

    /// <summary>The value with its lines after the first indented as the line its property is on, or will be on.</summary>
    private static string Indented(string objectText, string key, string value)
    {
        if (!value.Contains('\n'))
            return value;
        byte[] bytes = Encoding.UTF8.GetBytes(objectText);
        string indent = (PropertyStart(bytes, key) ?? FirstPropertyStart(bytes)) is { } start ? IndentOfLine(bytes, start) : "";
        return string.Join('\n', value.Split('\n').Select((line, i) => i == 0 || line == "" ? line : indent + line));
    }

    private static int? FirstPropertyStart(byte[] bytes)
    {
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            return reader.Read() && reader.Read() && reader.TokenType == JsonTokenType.PropertyName ? (int)reader.TokenStartIndex : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
