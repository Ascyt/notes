using System.Text;
using System.Text.Json;
using Notes.Features.Permissions;
using Semver;

namespace Notes.Features.Configuration;

// The text of a .perms.json, which has the same files as that of a .config.json (so the rest of the class edits both), and how the permissions
// get there out of a configuration from before they had a file of their own.
public static partial class ConfigText
{
    /// <summary>The comment above the folder's <c>perms</c>, a line each.</summary>
    private static readonly string[] PermsComment =
    [
        "Who may do what in this folder. Subfolders and files start from these permissions.",
        "\"inherit\": true also applies what the folder above gives to those the lists don't mention; false gives them nothing.",
        "Principals: \"u:<user name>\", \"g:<group>\", \"r:<role>\", \"l\" for all who are logged in, or \"a\" for all users (who may",
        "only be allowed to read, and to see the history, the configuration and the keywords).",
        "Admins may always do everything (but open what a password protects without it).",
        "Lists: rwAllow, rwReadOnly, rwDeny (see and change what is in it), cdAllow, cdCreateOnly, cdDeny (create and delete),",
        "historyAllow, historyExistingOnly (only of what exists now), historyDeny (see earlier states),",
        "listedAllow, listedDeny (shown in the listing of the folder above; its address works either way for whoever may read it),",
        "configAllow, configReadonly, configDeny (edit or see the configuration, .config.json; nobody else may, also without configDeny).",
        KeywordsListsComment
    ];

    /// <summary>How the lines start that the app wrote above <c>perms</c> in a configuration, in any version. The new file has its own.</summary>
    private static readonly string[] OldPermsCommentStarts =
    [
        "Who may do what in this folder.", "\"inherit\": true also applies", "Principals: \"u:<user name>\"", "only be allowed to read",
        "Admins may always do everything", "Lists: rwAllow,", "historyAllow, historyExistingOnly", "listedAllow, listedDeny"
    ];

    /// <summary>The same for the lines above <c>files</c> in a configuration, which told of the permissions too.</summary>
    private static readonly string[] OldFilesCommentStarts =
    [
        "The files of this folder, kept up to date automatically.", "The files of this folder, which the app keeps up to date.",
        "permissions of the folder; each is listed", "of the folder."
    ];

    /// <summary>
    /// The text of permissions that were never written: they permit nothing beyond what the folder above does, and have an entry for every file.
    /// </summary>
    public static string DefaultPerms(IEnumerable<string> fileNames, SemVersion version)
        => WithEntries(PermsUpToFiles(version, [], "{\n        \"inherit\": true,\n        " + DefaultListed + "\n    }"), fileNames,
            NewPermsEntry);

    /// <summary>The text of a single file's permissions (the editor of a file shows this) that were never written.</summary>
    public static string DefaultPermsFileBody()
        => "{\n    \"perms\": {\n        \"inherit\": true,\n        " + DefaultListed + "\n    }\n}\n";

    private static string NewPermsEntry(string name)
        => $"{{ \"name\": {Quote(name)}, \"perms\": {{ \"inherit\": true, {DefaultListed} }} }}";

    /// <summary>The text of a <c>.perms.json</c> with an entry for the file that changes nothing, unless there is one already.</summary>
    public static string? AddFilePerms(string text, string name)
        => Edit(text, (bytes, files) => FindEntry(files, name) is null ? Insert(bytes, files, NewPermsEntry(name)) : bytes);

    /// <summary>The start of a <c>.perms.json</c>, up to the bracket that opens <c>files</c>.</summary>
    /// <param name="ownComments">Lines (with their slashes) that go below the app's comment about the permissions.</param>
    /// <param name="perms">The value of <c>perms</c>, its lines after the first indented for where it goes; null to leave the property out.</param>
    private static StringBuilder PermsUpToFiles(SemVersion version, IEnumerable<string> ownComments, string? perms)
    {
        StringBuilder text = new();
        _ = text.Append("{\n    // The version of this file's format. Kept up to date automatically: don't change it.\n    \"version\": \"")
            .Append(version).Append("\",\n");
        foreach (string line in PermsComment)
            _ = text.Append("    // ").Append(line).Append('\n');
        foreach (string line in ownComments)
            _ = text.Append("    ").Append(line).Append('\n');
        if (perms is not null)
            _ = text.Append("    \"perms\": ").Append(perms).Append(",\n");
        return text.Append("    // ").Append(FilesComment).Append(" A file with \"inherit\": true and no other lists has the\n"
            + "    // permissions of the folder; each is listed by its own listedAllow.\n    \"files\": [");
    }

    // ---- Out of a configuration that has the permissions in it

    /// <summary>
    /// The text of the <c>.perms.json</c> with the permissions that the configuration (from before 2.3.0) has in it: each <c>perms</c> is taken
    /// over as it is written, with the comments in it, and so are the comments above that of the folder that aren't the app's. What isn't there,
    /// is there twice or isn't valid stays so. Null if the text isn't valid JSON or its root isn't an object.
    /// </summary>
    public static string? SplitOffPerms(string text, SemVersion version)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;

            List<string> folderPerms = [];
            List<string> ownComments = [];
            List<string> entries = [];
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                int propertyStart = (int)reader.TokenStartIndex;
                bool isPerms = reader.ValueTextEquals(PermsParser.PermsKey);
                bool isFiles = reader.ValueTextEquals(ConfigParser.FilesKey);
                _ = reader.Read();
                if (isPerms)
                {
                    folderPerms.Add(TakeValue(bytes, ref reader, propertyStart, "    "));
                    ownComments.AddRange(CommentAbove(bytes, propertyStart).Lines.Where(line => !StartsWithAny(line, OldPermsCommentStarts)));
                }
                else if (isFiles && reader.TokenType == JsonTokenType.StartArray)
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                        entries.Add(PermsOfEntry(bytes, ref reader));
                else
                    reader.Skip();
            }
            if (reader.TokenType != JsonTokenType.EndObject)
                return null;

            // (More than one is an error of the parser, as it was)
            string? perms = folderPerms.Count == 0 ? null : string.Join(",\n    \"perms\": ", folderPerms);
            StringBuilder result = PermsUpToFiles(version, ownComments, perms);
            for (int i = 0; i < entries.Count; i++)
                _ = result.Append("\n        ").Append(entries[i]).Append(i < entries.Count - 1 ? "," : "");
            return result.Append(entries.Count > 0 ? "\n    ]\n}\n" : "]\n}\n").ToString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The entry of a file as the <c>.perms.json</c> has it: its name and permissions, each as written. The reader is at the start of the entry
    /// of the configuration, and at its end after. (An entry that is no object is taken over as it is: an error in both files.)
    /// </summary>
    private static string PermsOfEntry(byte[] bytes, ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            return TakeValue(bytes, ref reader, (int)reader.TokenStartIndex, "        ");

        List<string> properties = [];
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            int start = (int)reader.TokenStartIndex;
            string key = reader.GetString()!;
            _ = reader.Read();
            string value = TakeValue(bytes, ref reader, start, "            ");
            if (key is ConfigParser.NameKey or PermsParser.PermsKey)
                properties.Add($"\"{key}\": {value}");
        }

        // On one line, as the app writes an entry, unless the permissions span lines
        return properties.Any(property => property.Contains('\n'))
            ? "{\n            " + string.Join(",\n            ", properties) + "\n        }"
            : "{ " + string.Join(", ", properties) + " }";
    }

    /// <summary>
    /// The value the reader is at, as it is written, with its lines after the first moved from where they were (by the indentation of the line
    /// of <paramref name="position"/>) to <paramref name="indent"/>. The reader is at its end after.
    /// </summary>
    private static string TakeValue(byte[] bytes, ref Utf8JsonReader reader, int position, string indent)
    {
        int start = (int)reader.TokenStartIndex;
        reader.Skip();
        string value = Encoding.UTF8.GetString(bytes[start..(int)reader.BytesConsumed]);
        return Dedent(value, IndentOfLine(bytes, position)).Replace("\n", "\n" + indent);
    }

    /// <summary>
    /// The text of the configuration (from before 2.3.0) without any <c>perms</c>, the folder's and each file's, and without the comment above
    /// the folder's. The app's comment above <c>files</c> no longer tells of permissions. Null if the text isn't valid JSON, its root isn't an
    /// object, or a <c>perms</c> can't be taken out of it (a comment between it and its comma).
    /// </summary>
    public static string? RemovePerms(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);

        // The comment above files first: it is behind that of perms, whose position stays the same
        if (PropertyStart(bytes, ConfigParser.FilesKey) is { } files)
        {
            (int from, int to, List<string> lines) = CommentAbove(bytes, files);
            string indent = IndentOfLine(bytes, files);
            List<string> kept = [.. lines.Where(line => !StartsWithAny(line, OldFilesCommentStarts))];
            if (kept.Count < lines.Count)
                bytes = Replace(bytes, from, to, string.Concat(kept.Append("// " + FilesComment).Select(line => indent + line + LineBreakAt(bytes, to))));
        }
        if (PropertyStart(bytes, PermsParser.PermsKey) is { } perms)
        {
            (int from, int to, _) = CommentAbove(bytes, perms);
            bytes = Replace(bytes, from, to, "");
        }

        string[] keys = [PermsParser.PermsKey];
        if (RemoveProperties(Encoding.UTF8.GetString(bytes), keys) is not { } result)
            return null;
        bytes = Encoding.UTF8.GetBytes(result);

        // Each entry of files, from the last one, so that the others stay where they are
        foreach (EntrySpan entry in Enumerable.Reverse(Find(bytes)?.Entries ?? []))
        {
            if (RemoveProperties(Encoding.UTF8.GetString(bytes[entry.Start..entry.End]), keys) is not { } without)
                return null;
            bytes = Replace(bytes, entry.Start, entry.End, without);
        }

        result = Encoding.UTF8.GetString(bytes);
        return IsObject(result) ? result : null;
    }

    private static bool IsObject(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, MaxDepth = 16 });
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Where the property of the root object starts, or null if there is none (or the text isn't valid up to it).</summary>
    private static int? PropertyStart(byte[] bytes, string key)
    {
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            while (reader.Read())
                if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1 && reader.ValueTextEquals(key))
                    return (int)reader.TokenStartIndex;
        }
        catch (JsonException)
        {
        }
        return null;
    }

    /// <summary>
    /// The lines with nothing but a <c>//</c> comment right above the line the position starts (none if something else is before it on its line):
    /// where the first starts, where the line of the position starts, and what they say, without their indentation.
    /// </summary>
    private static (int From, int To, List<string> Lines) CommentAbove(byte[] bytes, int position)
    {
        List<string> lines = [];
        if (!StartsLine(bytes, position))
            return (position, position, lines);

        int to = LineStart(bytes, position);
        int from = to;
        while (from > 0)
        {
            int above = LineStart(bytes, from - 1);
            string line = Encoding.UTF8.GetString(bytes[above..from]).Trim();
            if (!line.StartsWith("//", StringComparison.Ordinal))
                break;
            lines.Insert(0, line);
            from = above;
        }
        return (from, to, lines);
    }

    private static int LineStart(byte[] bytes, int position)
    {
        while (position > 0 && bytes[position - 1] != '\n')
            position--;
        return position;
    }

    /// <summary>The line break that ends right before the position.</summary>
    private static string LineBreakAt(byte[] bytes, int position)
        => position > 1 && bytes[position - 2] == '\r' ? "\r\n" : "\n";

    private static bool StartsWithAny(string commentLine, string[] starts)
        => starts.Any(start => commentLine[2..].TrimStart().StartsWith(start, StringComparison.Ordinal));
}
