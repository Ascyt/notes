using System.Text;
using System.Text.Json;

namespace Notes.Features.Configuration;

// Whether an entry is shown in the listing of its directory (listedAllow, listedDeny), as the text of a configuration says it.
public static partial class ConfigText
{
    /// <summary>
    /// What every new <c>perms</c> block says about being listed: shown to whoever is logged in. It is in each block (the folder's and every
    /// file's), so that hiding one entry from the listing doesn't hide what is in it or next to it.
    /// </summary>
    public const string DefaultListed = "\"" + ConfigParser.ListedAllowKey + "\": [\"l\"]";

    /// <summary>The line of the comment above the folder's <c>perms</c> about the listed lists.</summary>
    private const string ListedComment
        = "listedAllow, listedDeny (shown in the listing of the folder above; its address works either way for whoever may read it).";

    /// <summary>
    /// The text with <see cref="DefaultListed"/> added to every <c>perms</c> block (the folder's and each file's) that has neither of the
    /// listed lists, laid out as the block's other properties are. Nothing else changes, comments included. Null if the text isn't valid JSON
    /// or its root isn't an object.
    /// </summary>
    public static string? AddDefaultListed(string text)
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
                    || !reader.ValueTextEquals(ConfigParser.PermsKey))
                    continue;
                _ = reader.Read();
                if (reader.TokenType == JsonTokenType.StartObject)
                    insertions.AddRange(ListedInsertions(bytes, ref reader));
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

    /// <summary>
    /// What to insert where into the perms block the reader is at the start of, so that it has <see cref="DefaultListed"/>; nothing if it has
    /// a listed list already. Leaves the reader at the end of the block.
    /// </summary>
    private static List<(int At, string Text)> ListedInsertions(byte[] bytes, ref Utf8JsonReader reader)
    {
        int open = (int)reader.TokenStartIndex;
        int lastStart = -1;
        int lastEnd = -1;
        bool hasListed = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            hasListed |= reader.ValueTextEquals(ConfigParser.ListedAllowKey) || reader.ValueTextEquals(ConfigParser.ListedDenyKey);
            lastStart = (int)reader.TokenStartIndex;
            _ = reader.Read();
            reader.Skip();
            lastEnd = (int)reader.BytesConsumed;
        }

        if (hasListed)
            return [];
        if (lastStart < 0)
            return [(open + 1, " " + DefaultListed + " ")];
        if (!StartsLine(bytes, lastStart))
            return [(lastEnd, ", " + DefaultListed)];

        // On a line of its own, as the others are: the comma right after the last value, the new property after a comment on its line
        int lineEnd = EndOfLine(bytes, lastEnd);
        string lineBreak = lineEnd < bytes.Length && bytes[lineEnd] == '\r' ? "\r\n" : "\n";
        return [(lineEnd, lineBreak + IndentOfLine(bytes, lastStart) + DefaultListed), (lastEnd, ",")];
    }
}
