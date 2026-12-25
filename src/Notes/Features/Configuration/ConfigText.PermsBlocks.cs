using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notes.Features.Permissions;

namespace Notes.Features.Configuration;

// What a migration adds to every perms block, the folder's and each file's.
public static partial class ConfigText
{
    /// <summary>What <see cref="PermsComment"/> says of the lists about keywords.</summary>
    private const string KeywordsListsComment = "keywordsAllow, keywordsReadonly, keywordsDeny (the same for the keywords, .keywords.json).";

    /// <summary>The line about the lists of the configuration, as the app wrote it when there were none about keywords.</summary>
    [GeneratedRegex(@"^([ \t]*// )configAllow, configReadonly, configDeny \(edit or see[^\r\n]*", RegexOptions.Multiline)]
    private static partial Regex ConfigListsComment { get; }

    /// <summary>
    /// The text of a <c>.perms.json</c> (from before 1.1.0) in which every block has its <c>config</c> lists as its <c>keywords</c> lists too, as
    /// they are written there, laid out as the block's other properties are. The app's comment tells of the new lists. Nothing else changes.
    /// Null if the text isn't valid JSON or its root isn't an object.
    /// </summary>
    public static string? AddKeywordsLists(string text)
    {
        string? added = AddToPermsBlocks(text, lists => PermsParser.KeywordsKeys.Any(lists.ContainsKey) ? []
            : PermsParser.ConfigKeys.Zip(PermsParser.KeywordsKeys).Where(pair => lists.ContainsKey(pair.First))
                .Select(pair => $"\"{pair.Second}\": {lists[pair.First]}"));
        return added is null || added.Contains(KeywordsListsComment, StringComparison.Ordinal) ? added
            : ConfigListsComment.Replace(added, line => line.Value + (added.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n")
                + line.Groups[1].Value + KeywordsListsComment, 1);
    }

    /// <summary>
    /// The text with properties added at the end of every <c>perms</c> block, laid out as the block's others are. Nothing else changes, comments
    /// included. Null if the text isn't valid JSON or its root isn't an object.
    /// </summary>
    /// <param name="toAdd">What a block gets (<c>"key": value</c>), from what it has: its values as they are written, by key.</param>
    private static string? AddToPermsBlocks(string text, Func<IReadOnlyDictionary<string, string>, IEnumerable<string>> toAdd)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        List<(int At, string Text)> insertions = [];
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;

            while (reader.Read())
            {
                // The perms of the folder (a property of the root, depth 1) and of each file (of an entry of files, depth 3)
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth is not (1 or 3)
                    || !reader.ValueTextEquals(PermsParser.PermsKey))
                    continue;
                _ = reader.Read();
                if (reader.TokenType == JsonTokenType.StartObject)
                    insertions.AddRange(InsertionsInto(bytes, ref reader, toAdd));
            }
        }
        catch (JsonException)
        {
            return null;
        }

        // From the back, so that the positions before each one stay where they are (at the same position, the later one in the list goes first)
        foreach ((int at, string inserted) in insertions.OrderByDescending(insertion => insertion.At))
            bytes = Replace(bytes, at, at, inserted);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>What to insert where into the perms block the reader is at the start of. Leaves the reader at the end of the block.</summary>
    private static List<(int At, string Text)> InsertionsInto(byte[] bytes, ref Utf8JsonReader reader,
        Func<IReadOnlyDictionary<string, string>, IEnumerable<string>> toAdd)
    {
        int open = (int)reader.TokenStartIndex;
        int lastStart = -1;
        int lastEnd = -1;
        Dictionary<string, string> values = [];
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            lastStart = (int)reader.TokenStartIndex;
            string key = reader.GetString()!;
            _ = reader.Read();
            int valueStart = (int)reader.TokenStartIndex;
            reader.Skip();
            lastEnd = (int)reader.BytesConsumed;
            values[key] = Encoding.UTF8.GetString(bytes[valueStart..lastEnd]);
        }

        string[] added = [.. toAdd(values)];
        if (added.Length == 0)
            return [];
        if (lastStart < 0)
            return [(open + 1, " " + string.Join(", ", added) + " ")];
        if (!StartsLine(bytes, lastStart))
            return [(lastEnd, ", " + string.Join(", ", added))];

        // On lines of their own, as the others are: the comma right after the last value, the new ones after a comment on its line
        int lineEnd = EndOfLine(bytes, lastEnd);
        string lineBreak = (lineEnd < bytes.Length && bytes[lineEnd] == '\r' ? "\r\n" : "\n") + IndentOfLine(bytes, lastStart);
        return [(lineEnd, lineBreak + string.Join("," + lineBreak, added)), (lastEnd, ",")];
    }
}
