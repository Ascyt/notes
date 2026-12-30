using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Notes.Features.Configuration;

// What a configuration is shown without to users who aren't admins (ConfigForUsers): entries of files, and the hashes of passwords.
public static partial class ConfigText
{
    /// <summary>What is shown in place of the hash of a password. (Not a hash, so it can't be saved as one.)</summary>
    public const string HiddenHash = "(hidden)";

    /// <summary>How a hash of a password looks, wherever it is (<see cref="Passwords.PasswordHashing"/>).</summary>
    [GeneratedRegex(@"\$2[abxy]?\$\d\d\$[./A-Za-z0-9]{53}")]
    private static partial Regex Hash();

    /// <summary>The text with every hash of a password masked, also one in a comment. Null if it isn't valid JSON.</summary>
    public static string? HideHashes(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        List<(int Start, int End)> found = [];
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals(ConfigParser.PasswordHashKey))
                    continue;
                _ = reader.Read();
                int start = (int)reader.TokenStartIndex;
                reader.Skip();
                found.Add((start, (int)reader.BytesConsumed));
            }
        }
        catch (JsonException)
        {
            return null;
        }

        foreach ((int start, int end) in Enumerable.Reverse(found))
            bytes = Replace(bytes, start, end, Quote(HiddenHash));
        return Hash().Replace(Encoding.UTF8.GetString(bytes), HiddenHash);
    }

    /// <summary>The text without the entries of the files that are hidden (<see cref="TakeFile"/>).</summary>
    public static string WithoutFiles(string text, Func<string, bool> isHidden)
    {
        foreach (string name in FileNames(text) ?? [])
            if (isHidden(name) && TakeFile(text, name) is var (without, _))
                text = without;
        return text;
    }

    /// <summary>
    /// The text without the entry of the file, and the entry itself, for <see cref="PutBackFile"/>. What belongs to it goes with it: the comment
    /// lines right above it, and one behind it on its line. Null if it has no entry.
    /// </summary>
    public static (string Text, string Entry)? TakeFile(string text, string name)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (Find(bytes) is not { } files || FindEntry(files, name) is not { } entry)
            return null;

        (int from, _, List<string> comments) = CommentAbove(bytes, entry.Start);
        int afterComma = AfterSeparator(bytes, entry.End);
        int to = afterComma >= 0 ? Array.IndexOf(bytes, (byte)',', entry.End) + 1 : entry.End;

        // The rest of its line, if that is nothing but a comment
        int rest = to;
        while (rest < bytes.Length && bytes[rest] is (byte)' ' or (byte)'\t')
            rest++;
        int lineEnd = Array.IndexOf(bytes, (byte)'\n', rest);
        if (lineEnd > 0 && Encoding.UTF8.GetString(bytes[rest..lineEnd]).Trim() is var behind && (behind == "" || behind.StartsWith("//", StringComparison.Ordinal)))
        {
            if (behind != "")
                comments.Add(behind);
            // (With the line break, if its lines go as a whole)
            to = StartsLine(bytes, from) ? lineEnd + 1 : lineEnd;
        }

        string own = Dedent(Encoding.UTF8.GetString(bytes[entry.Start..entry.End]), IndentOfLine(bytes, entry.Start));
        string taken = string.Concat(comments.Select(comment => comment + "\n")) + own;
        byte[] without = Replace(bytes, from, to, "");
        // The last one has no comma after it: the one before it goes instead
        if (afterComma < 0 && files.Entries.IndexOf(entry) is > 0 and var index
            && Array.IndexOf(without, (byte)',', files.Entries[index - 1].End) is >= 0 and var comma && comma < from)
            without = Replace(without, comma, comma + 1, "");

        string result = Encoding.UTF8.GetString(without);
        return IsObject(result) && FileNames(result)?.Count == files.Entries.Count - 1 ? (result, taken) : TakeFileWithoutComments(text, entry.Name!);
    }

    /// <summary>For a text laid out so that the entry can't be taken out of it: the same, but all comments are gone.</summary>
    private static (string Text, string Entry)? TakeFileWithoutComments(string text, string name)
    {
        JsonNode root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!;
        JsonArray files = root[ConfigParser.FilesKey]!.AsArray();
        JsonNode entry = files.Single(file => (string?)file![ConfigParser.NameKey] == name)!;
        _ = files.Remove(entry);
        JsonSerializerOptions options = new(StringOptions) { WriteIndented = true, IndentSize = 4, NewLine = "\n" };
        return (root.ToJsonString(options) + "\n", entry.ToJsonString(StringOptions));
    }

    /// <summary>The text with an entry that <see cref="TakeFile"/> took out of it (which goes last). Null if the text can't be edited.</summary>
    public static string? PutBackFile(string text, string entry)
        => Edit(text, (bytes, files) => Insert(bytes, files, entry));
}
