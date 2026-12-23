using System.Text;
using System.Text.Json;
using Notes.Features.Keywords;

namespace Notes.Features.Configuration;

// The lists of keywords, as the app changes them by itself (docs/administration/keywords.md, The empty lists; Copying, moving, archiving)
public static partial class ConfigText
{
    private const string EmptyList = "[]";

    /// <summary>Where the <c>keywords</c> of a file's entry are, and where they would go. Byte offsets as in <see cref="EntrySpan"/>.</summary>
    /// <param name="PreviousEnd">The end of the property before them, or -1.</param>
    /// <param name="LastProperty">Where the last property of the entry starts, or -1 where it has none.</param>
    private sealed record KeywordsSpan(int Property, int PreviousEnd, int Value, int ValueEnd, int LastProperty, int LastPropertyEnd);

    /// <summary>
    /// The text with an empty list of keywords in the entry of every file that has none (<paramref name="areThere"/>), or without the empty
    /// ones. One with anything in it, a comment included, stays. Null if the text can't be edited.
    /// </summary>
    public static string? SetEmptyKeywordLists(string text, bool areThere)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (FindKeywords(bytes) is not var (_, files))
            return null;

        List<(int From, int To, string Text)> edits = [];
        foreach (KeywordsSpan file in files)
            if (areThere && file.Property < 0 && file.LastProperty >= 0)
            {
                string separator = StartsLine(bytes, file.LastProperty) ? ",\n" + IndentOfLine(bytes, file.LastProperty) : ", ";
                edits.Add((file.LastPropertyEnd, file.LastPropertyEnd, $"{separator}\"{KeywordsParser.KeywordsKey}\": {EmptyList}"));
            }
            else if (!areThere && file.Property >= 0 && bytes[file.Value] == '[' && HoldsOnlySpace(bytes, file.Value + 1, file.ValueEnd - 1))
            {
                // With the comma after it, or the one before it if it is the last property
                int afterComma = AfterSeparator(bytes, file.ValueEnd);
                edits.Add(afterComma >= 0 ? (file.Property, afterComma, "") : (file.PreviousEnd >= 0 ? file.PreviousEnd : file.Property, file.ValueEnd, ""));
            }
        return ReplaceAll(text, bytes, edits);
    }

    /// <summary>The text with every list of keywords in it emptied, the directory's own and those of its files. Null if it can't be edited.</summary>
    public static string? WithoutKeywords(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (FindKeywords(bytes) is not var (own, files))
            return null;
        return ReplaceAll(text, bytes, [.. files.Append(own).Where(list => list.Property >= 0 && bytes[list.Value] == '[')
            .OrderBy(list => list.Value).Select(list => (list.Value, list.ValueEnd, EmptyList))]);
    }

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

    /// <summary>The lists of the directory and of each file's entry. Null if the text isn't a configuration that can be edited.</summary>
    private static (KeywordsSpan Own, List<KeywordsSpan> Files)? FindKeywords(byte[] bytes)
    {
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;
            List<KeywordsSpan>? files = null;
            KeywordsSpan own = ReadKeywords(ref reader, ref files, readsFiles: true);
            return files is null ? null : (own, files);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the object the reader is at, to its end.</summary>
    /// <param name="files">Gets the lists of the entries in <c>files</c>, if it is the root that is read (<paramref name="readsFiles"/>).</param>
    private static KeywordsSpan ReadKeywords(ref Utf8JsonReader reader, ref List<KeywordsSpan>? files, bool readsFiles)
    {
        KeywordsSpan found = new(-1, -1, -1, -1, -1, -1);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            int property = (int)reader.TokenStartIndex;
            bool isKeywords = reader.ValueTextEquals(KeywordsParser.KeywordsKey);
            bool isFiles = readsFiles && reader.ValueTextEquals(ConfigParser.FilesKey);
            _ = reader.Read();
            int value = (int)reader.TokenStartIndex;
            if (isFiles && reader.TokenType == JsonTokenType.StartArray)
            {
                List<KeywordsSpan> entries = [];
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    if (reader.TokenType == JsonTokenType.StartObject)
                        entries.Add(ReadKeywords(ref reader, ref files, readsFiles: false));
                    else
                        reader.Skip();
                files = entries;
            }
            else
                reader.Skip();

            int end = (int)reader.BytesConsumed;
            if (isKeywords)
                found = found with { Property = property, PreviousEnd = found.LastPropertyEnd, Value = value, ValueEnd = end };
            found = found with { LastProperty = property, LastPropertyEnd = end };
        }
        return found;
    }

    /// <summary>The text with all of the edits, which are in its order and don't overlap, in one go (a directory may have many files).</summary>
    private static string ReplaceAll(string text, byte[] bytes, List<(int From, int To, string Text)> edits)
    {
        if (edits.Count == 0)
            return text;
        using MemoryStream result = new(bytes.Length);
        int copied = 0;
        foreach ((int from, int to, string replacement) in edits)
        {
            result.Write(bytes.AsSpan(copied, from - copied));
            result.Write(Encoding.UTF8.GetBytes(replacement));
            copied = to;
        }
        result.Write(bytes.AsSpan(copied));
        return Encoding.UTF8.GetString(result.ToArray());
    }
}
