using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Notes.Features.Keywords;
using Semver;

namespace Notes.Features.Configuration;

/// <summary>
/// Edits the text of a folder's configuration file (JSON with comments) without reading it into an object and writing it out again, which
/// would lose the comments and the way it is laid out. Only the parts that change are touched: the file entries (<c>files</c>) are kept in step
/// with the files of the folder as they are added, renamed and removed (see <see cref="FolderConfigStore"/>), and the editor of a single file
/// shows and replaces one entry. Every method returns null if the text can't be edited: it is not valid JSON, or has no <c>files</c> array.
/// </summary>
public static partial class ConfigText
{
    private static readonly JsonReaderOptions ReaderOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = false,
        MaxDepth = 16 };

    private static readonly JsonSerializerOptions StringOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Where an entry of <c>files</c> is in the text. All positions are byte offsets, the end ones exclusive; -1 where there is none.
    /// </summary>
    private sealed record EntrySpan(string? Name, int Start, int End, int NameProperty, int NamePropertyEnd, int NameValue, int NameValueEnd,
        int OtherProperty, int OtherPropertyEnd);

    private sealed record FilesSpan(int ArrayStart, int ArrayEnd, List<EntrySpan> Entries);

    // ---- What the configuration of a folder starts as

    /// <summary>
    /// The text of a configuration that was never written: it sets nothing beyond what the folder above does, keeps the folder in the
    /// history (unless <paramref name="gitignore"/>), and has an entry for every file.
    /// </summary>
    public static string Default(IEnumerable<string> fileNames, SemVersion version, bool gitignore = false)
    {
        StringBuilder text = new();
        text.Append($$"""
                    {
                        // The version of this file's format. Kept up to date automatically: don't change it.
                        "version": "{{version}}",
                        // true leaves the files of this folder and its subfolders out of the history (.config.json and .perms.json are always kept).
                        // What a subfolder sets in its own configuration counts there instead.
                        "gitignore": {{(gitignore ? "true" : "false")}},
                        // {{PasswordComment(FolderProtects)}}
                        // {{FilesHavePasswordsToo}}
                        "password": null,
                        // {{ArchiveComment[0]}}
                        // {{ArchiveComment[1]}}
                        {{DisabledArchive}},
                        // {{OptionsComment[0]}}
                        // {{OptionsComment[1]}}
                        {{NoOptions}},
                        // {{ForcedOptionsComment}}
                        {{NoForcedOptions}},
                        // {{UseKeywordsFromComment[0]}}
                        // {{UseKeywordsFromComment[1]}}
                        {{NoUseKeywordsFrom}},
                        // {{KeywordDefaultComment}}
                        {{NoKeywordDefault}},
                        // {{KeywordsComment[0]}}
                        // {{KeywordsComment[1]}}
                        // {{KeywordsComment[2]}}
                        {{NoKeywords}},
                        // {{FilesComment}}
                        "files": [
                    """);
        return WithEntries(text, fileNames, NewEntry);
    }

    private const string FilesComment = "The files of this folder, kept up to date automatically.";

    /// <summary>The text (which ends with the opening bracket of <c>files</c>) with an entry for each file, in order, and its end.</summary>
    private static string WithEntries(StringBuilder text, IEnumerable<string> fileNames, Func<string, string> newEntry)
    {
        string[] names = [.. fileNames.Order(StringComparer.OrdinalIgnoreCase)];
        for (int i = 0; i < names.Length; i++)
            _ = text.Append("\n        ").Append(newEntry(names[i])).Append(i < names.Length - 1 ? "," : "");

        _ = text.Append(names.Length > 0 ? "\n    ]\n}\n" : "]\n}\n");
        return text.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>The text of a single file's configuration (the editor of a file shows this) that was never written.</summary>
    public static string DefaultFileBody()
        => "{\n    // " + PasswordComment("this file")
           + "\n    \"password\": null,\n    // " + FileOptionsComment + "\n    " + NoOptions + ",\n    // " + ForcedOptionsComment + "\n    "
           + NoForcedOptions + "\n}\n";

    /// <summary>The comment above the <c>options</c> of a single file's configuration.</summary>
    private const string FileOptionsComment
        = "Options of this file, for everyone who doesn't set otherwise. The sliders button (P) shows every option, its value and what it means.";

    /// <summary>What the comment above <c>"password": null</c> says, so that it is clear from the file alone how one is set.</summary>
    private static string PasswordComment(string protects)
        => $"A password protects {protects}, admins included. null for none; saving replaces a password with its hash (passwordHash).";

    private const string FolderProtects = "this folder and everything in it";
    private const string FilesHavePasswordsToo = "The entry of a file can have a \"password\" too.";

    private static string NewEntry(string name)
        => $"{{ \"name\": {Quote(name)} }}";

    private static string Quote(string text)
        => JsonSerializer.Serialize(text, StringOptions);

    // ---- The version

    /// <summary>
    /// The text with <c>version</c> set to the version: its value replaced if the root object has the property, otherwise the property added
    /// first. Nothing else changes, comments included. Null if the text isn't valid JSON or its root isn't an object.
    /// </summary>
    public static string? SetVersion(string text, SemVersion version)
        => SetRootString(text, ConfigParser.VersionKey, version.ToString());

    /// <summary>
    /// The text with <c>passwordHash</c> set to the hash, as <see cref="SetVersion"/> sets the version. A <c>"password": null</c> is replaced
    /// by it, so the file doesn't say both.
    /// </summary>
    public static string? SetPasswordHash(string text, string hash)
        => SetRootString(text, ConfigParser.PasswordHashKey, hash, replacesNull: ConfigParser.PasswordKey);

    /// <summary>
    /// The text with the property of the root object set to the string: its value replaced if it is there (as a string), otherwise the property
    /// added first, or in place of the property <paramref name="replacesNull"/> if that is there with null. Null if the text isn't valid JSON or
    /// its root isn't an object.
    /// </summary>
    private static string? SetRootString(string text, string key, string newValue, string? replacesNull = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string value = Quote(newValue);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;

            int open = (int)reader.TokenStartIndex;
            int firstProperty = -1;
            (int Start, int End)? nullToReplace = null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                int propertyStart = (int)reader.TokenStartIndex;
                if (firstProperty < 0)
                    firstProperty = propertyStart;

                bool isKey = reader.ValueTextEquals(key);
                bool isReplaced = replacesNull is not null && reader.ValueTextEquals(replacesNull);
                _ = reader.Read();
                if (isKey && reader.TokenType == JsonTokenType.String)
                    return Encoding.UTF8.GetString(Replace(bytes, (int)reader.TokenStartIndex, (int)reader.BytesConsumed, value));
                if (isReplaced && reader.TokenType == JsonTokenType.Null)
                    nullToReplace = (propertyStart, (int)reader.BytesConsumed);

                reader.Skip();
            }

            if (reader.TokenType != JsonTokenType.EndObject)
                return null;

            string property = $"\"{key}\": {value}";
            if (nullToReplace is var (start, end))
                return Encoding.UTF8.GetString(Replace(bytes, start, end, property));

            // Added first, laid out like the properties are: on a line of its own if they are, otherwise next to them
            string inserted = firstProperty < 0 ? "\n" + IndentOfLine(bytes, open) + "    " + property + "\n" + IndentOfLine(bytes, open)
                : StartsLine(bytes, firstProperty) ? "\n" + IndentOfLine(bytes, firstProperty) + property + ","
                : " " + property + ",";
            return Encoding.UTF8.GetString(Replace(bytes, open + 1, open + 1, inserted));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ---- Passwords

    /// <summary>
    /// The folder's own <c>password</c> as it was typed (a string, before it is saved as its hash), or null if there is none (or null, or the
    /// text isn't valid).
    /// </summary>
    public static string? FolderPassword(string text)
    {
        try
        {
            Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(text), ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isPassword = reader.ValueTextEquals(ConfigParser.PasswordKey);
                _ = reader.Read();
                if (isPassword)
                    return reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                reader.Skip();
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }

    /// <summary>
    /// The text with each <c>password</c> (of the root object, or of an entry of <c>files</c>) replaced by a <c>passwordHash</c> with the hash
    /// of it, where it was; one that is null stays. Nothing else changes, comments included. Null if the text isn't valid JSON or a password
    /// is neither a string nor null.
    /// </summary>
    public static string? HashPasswords(string text, Func<string, string> hashOf)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        // Where each password is (the property from its name to the end of its value), replaced from the last one so the others stay where they are
        List<(int Start, int End, string Password)> found = [];
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            bool inFiles = false;
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray && reader.CurrentDepth == 1)
                    inFiles = false;
                if (reader.TokenType != JsonTokenType.PropertyName)
                    continue;

                // The root's own properties are at depth 1, those of an entry of files at depth 3
                bool atRoot = reader.CurrentDepth == 1;
                if (atRoot)
                    inFiles = reader.ValueTextEquals(ConfigParser.FilesKey);
                if (!(atRoot || (inFiles && reader.CurrentDepth == 3)) || !reader.ValueTextEquals(ConfigParser.PasswordKey))
                    continue;

                int start = (int)reader.TokenStartIndex;
                _ = reader.Read();
                // (null is no password, and stays as it is)
                if (reader.TokenType == JsonTokenType.Null)
                    continue;
                if (reader.TokenType != JsonTokenType.String)
                    return null;
                found.Add((start, (int)reader.BytesConsumed, reader.GetString()!));
            }
        }
        catch (JsonException)
        {
            return null;
        }

        foreach ((int start, int end, string password) in Enumerable.Reverse(found))
            bytes = Replace(bytes, start, end, $"\"{ConfigParser.PasswordHashKey}\": {Quote(hashOf(password))}");
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// The text with <c>"password": null</c> and its comment added before <c>files</c>, where <see cref="Default"/> has it, so that an older
    /// file says how a password is set too. Unchanged if the folder has a <c>password</c> or <c>passwordHash</c> already, or no <c>files</c>
    /// (which the parser reports). Nothing else changes, comments included. Null if the text isn't valid JSON or its root isn't an object.
    /// </summary>
    public static string? AddNoPassword(string text)
        => InsertBeforeFiles(text, [ConfigParser.PasswordKey, ConfigParser.PasswordHashKey],
            [PasswordComment(FolderProtects), FilesHavePasswordsToo], $"\"{ConfigParser.PasswordKey}\": null");

    /// <summary>
    /// The text with <c>archive</c> added before <c>files</c>, as in <see cref="Default"/> (not archived, with its comment), as
    /// <see cref="AddNoPassword"/> adds the password. Unchanged if it has one already, or no <c>files</c>.
    /// </summary>
    public static string? AddDisabledArchive(string text)
        => InsertBeforeFiles(text, [ConfigParser.ArchiveKey], ArchiveComment, DisabledArchive);

    /// <summary>
    /// The text with <c>"archive": null</c>: in place of the value <c>archive</c> has, or added before <c>files</c> (with its comment) if it has
    /// none. What a folder below an <c>onLowestLevel</c> one says, which leaves it to that one. Nothing else changes, comments included. Null if
    /// the text isn't valid JSON or its root isn't an object.
    /// </summary>
    public static string? SetArchiveToInherit(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isArchive = reader.ValueTextEquals(ConfigParser.ArchiveKey);
                _ = reader.Read();
                int valueStart = (int)reader.TokenStartIndex;
                reader.Skip();
                if (isArchive)
                    return Encoding.UTF8.GetString(Replace(bytes, valueStart, (int)reader.BytesConsumed, "null"));
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return InsertBeforeFiles(text, [ConfigParser.ArchiveKey], ArchiveComment, $"\"{ConfigParser.ArchiveKey}\": null");
    }

    /// <summary>What a folder that isn't archived says, with every setting at its default (principle 21).</summary>
    private const string DisabledArchive
        = "\"archive\": { \"enabled\": false, \"filetype\": \"7z\", \"compressionLevel\": 2, \"encrypted\": false, \"onLowestLevel\": false }";

    /// <summary>
    /// The text with <c>"options": {}</c> and <c>"forcedOptions": {}</c> added before <c>files</c>, with their comments, as in <see cref="Default"/>.
    /// Each is left as it is if it is there already. Unchanged without <c>files</c>.
    /// </summary>
    public static string? AddNoOptions(string text)
        => InsertBeforeFiles(text, [ConfigParser.OptionsKey], OptionsComment, NoOptions) is { } withOptions
            ? InsertBeforeFiles(withOptions, [ConfigParser.ForcedOptionsKey], [ForcedOptionsComment], NoForcedOptions)
            : null;

    /// <summary>
    /// The text with the settings of keywords added before <c>files</c>, with their comments and nothing set, as in <see cref="Default"/>. Each is
    /// left as it is if it is there already. Unchanged without <c>files</c>.
    /// </summary>
    public static string? AddNoKeywords(string text)
        => InsertBeforeFiles(text, [KeywordsParser.UseFromKey], UseKeywordsFromComment, NoUseKeywordsFrom) is { } withSources
            && InsertBeforeFiles(withSources, [KeywordsParser.DefaultKey], [KeywordDefaultComment], NoKeywordDefault) is { } withDefault
                ? InsertBeforeFiles(withDefault, [KeywordsParser.KeywordsKey], KeywordsComment, NoKeywords)
                : null;

    private const string NoUseKeywordsFrom = "\"" + KeywordsParser.UseFromKey + "\": null";
    private const string NoKeywordDefault = "\"" + KeywordsParser.DefaultKey + "\": null";
    private const string NoKeywords = "\"" + KeywordsParser.KeywordsKey + "\": []";

    private static readonly string[] UseKeywordsFromComment =
    [
        "Whose keywords the files here and below can use: [{ \"path\": \"/people\", \"recursive\": true }]. null is as the folder above says;",
        "where none says anything, files can use the keywords of their own folder."
    ];

    private const string KeywordDefaultComment
        = "What the keywords of what is in this folder have in common, such as { \"namePrefix\": \"@\", \"type\": \"link\" }.";

    private static readonly string[] KeywordsComment =
    [
        "Names that Markdown files can mention this folder by: [{ \"name\": \"@team\" }].",
        "Next to its name, each can have: inherit, type (\"default\", \"link\", \"inplace\"), title, includeWhitespace, requireExplicitTag, editorColor, previewColor.",
        "The entry of a file can have \"keywords\" too."
    ];

    private const string NoOptions = "\"" + ConfigParser.OptionsKey + "\": {}";
    private const string NoForcedOptions = "\"" + ConfigParser.ForcedOptionsKey + "\": {}";

    /// <summary>The lines of the comment above <c>options</c>, which says where to see them all (the file doesn't list them).</summary>
    private static readonly string[] OptionsComment =
    [
        "Options of this folder and of what is in it (the order, the names of new entries, a lock, ...). Users may set otherwise for themselves.",
        "The sliders button (P) shows every option, its value and what it means. A file's entry can have options and forcedOptions too."
    ];

    private const string ForcedOptionsComment = "As options, but nobody can set otherwise, admins included.";

    /// <summary>The lines of the comment above <c>archive</c>.</summary>
    private static readonly string[] ArchiveComment =
    [
        "true keeps this folder in an archive (_.7z or _.zip in it), unzipped while it is used and zipped again after a while.",
        "filetype: \"7z\" or \"zip\". compressionLevel: 0 (none; for 7z the least), 1, 2 or 3 (most). encrypted: with the folder's password.",
        "onLowestLevel: true archives only the folders below that hold files, instead of this one. Below such a folder, null leaves it to that one."
    ];

    /// <summary>
    /// The text with the property (and the comment above it, a line for each) added to the root object right before <c>files</c>, laid out as
    /// the other properties are. Unchanged if one of <paramref name="presentKeys"/> is there already, or there is no <c>files</c>.
    /// </summary>
    private static string? InsertBeforeFiles(string text, string[] presentKeys, string[] commentLines, string property)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;

            // The end of the property before files (or the opening brace), which the new property goes after, and where files starts
            int afterPrevious = (int)reader.BytesConsumed;
            int files = -1;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                foreach (string present in presentKeys)
                    if (reader.ValueTextEquals(present))
                        return text;
                if (files < 0 && reader.ValueTextEquals(ConfigParser.FilesKey))
                    files = (int)reader.TokenStartIndex;

                _ = reader.Read();
                reader.Skip();
                if (files < 0)
                    afterPrevious = (int)reader.BytesConsumed;
            }

            if (reader.TokenType != JsonTokenType.EndObject)
                return null;
            if (files < 0)
                return text;

            if (!StartsLine(bytes, files))
                return Encoding.UTF8.GetString(Replace(bytes, files, files, property + ", "));

            // On lines of their own, after the comma and a comment on the line of the property before, so that a comment above files stays there
            string indent = IndentOfLine(bytes, files);
            int at = EndOfLine(bytes, afterPrevious);
            string lineBreak = at < bytes.Length && bytes[at] == '\r' ? "\r\n" : "\n";
            string comment = string.Concat(commentLines.Select(line => lineBreak + indent + "// " + line));
            return Encoding.UTF8.GetString(Replace(bytes, at, at, comment + lineBreak + indent + property + ","));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where the line of the position ends, past a comma and a <c>//</c> comment on it: before its line break (or a carriage return before it).
    /// Anything else on the line ends it right there.
    /// </summary>
    private static int EndOfLine(byte[] bytes, int position)
    {
        int i = position;
        while (i < bytes.Length && bytes[i] is (byte)' ' or (byte)'\t')
            i++;
        if (i < bytes.Length && bytes[i] == ',')
            i++;

        int afterComma = i;
        while (i < bytes.Length && bytes[i] is (byte)' ' or (byte)'\t')
            i++;
        if (i + 1 < bytes.Length && bytes[i] == '/' && bytes[i + 1] == '/')
        {
            while (i < bytes.Length && bytes[i] != '\n')
                i++;
            return i > 0 && bytes[i - 1] == '\r' ? i - 1 : i;
        }

        return i < bytes.Length && bytes[i] is (byte)'\n' or (byte)'\r' ? i : afterComma;
    }

    // ---- The names of the files

    /// <summary>The names of the entries of <c>files</c>.</summary>
    public static IReadOnlyList<string>? FileNames(string text)
        => Find(Encoding.UTF8.GetBytes(text))?.Entries.Select(entry => entry.Name ?? "").ToList();

    /// <summary>The text with an entry for the file, unless there is one already.</summary>
    public static string? AddFile(string text, string name)
        => Edit(text, (bytes, files) => FindEntry(files, name) is null ? Insert(bytes, files, NewEntry(name)) : bytes);

    /// <summary>The text without the entry of the file, and the comma that belongs to it.</summary>
    public static string? RemoveFile(string text, string name)
        => Edit(text, (bytes, files) =>
        {
            if (FindEntry(files, name) is not { } entry)
                return bytes;

            // The comma after it goes with it, and the white space up to what follows (which may be a comment of the next entry, that stays).
            // The last one has none after it: it takes the comma before it along instead.
            int index = files.Entries.IndexOf(entry);
            int afterComma = AfterSeparator(bytes, entry.End);
            (int from, int to) = afterComma >= 0 ? (entry.Start, afterComma)
                : index > 0 ? (files.Entries[index - 1].End, entry.End)
                : (files.ArrayStart + 1, entry.End);
            return Replace(bytes, from, to, "");
        });

    /// <summary>
    /// The text with the entry of the file under another name, which is all that changes (what its comments say stays). An entry the new name
    /// has already (left over from a file that was removed from outside the app) goes: the file takes its own permissions along, and there
    /// must never be two entries of one name.
    /// </summary>
    public static string? RenameFile(string text, string oldName, string newName)
    {
        // (Changing only the case finds the file's own entry under the new name)
        if (!string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) && FileNames(text)?.Contains(newName,
            StringComparer.OrdinalIgnoreCase) == true)
            text = RemoveFile(text, newName)!;

        return Edit(text, (bytes, files) => FindEntry(files, oldName) is { NameValue: >= 0 } entry
            ? Replace(bytes, entry.NameValue, entry.NameValueEnd, Quote(newName))
            : bytes);
    }

    // ---- The entry of a single file

    /// <summary>
    /// The entry of the file as the editor of a single file shows it: the object without its name, which is the file's own (<c>{}</c> if that
    /// is all it has). Null if the file has no entry, or the text can't be read.
    /// </summary>
    public static string? GetFileBody(string text, string name)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (Find(bytes) is not { } files || FindEntry(files, name) is not { } entry)
            return null;
        // (An entry the app made, without anything but the name)
        if (entry.OtherProperty < 0 && entry.NameProperty >= 0 && HoldsOnlySpace(bytes, entry.Start + 1, entry.NameProperty)
            && HoldsOnlySpace(bytes, entry.NamePropertyEnd, entry.End - 1))
            return "{}\n";

        // Name and comma go (what is written between the properties stays); if the name is the only property there is no comma
        int afterComma = entry.NameProperty < 0 ? -1 : AfterSeparator(bytes, entry.NamePropertyEnd);
        (int from, int to) = entry.NameProperty < 0 ? (0, 0)
            : entry.OtherProperty < 0 ? (entry.NameProperty, entry.NamePropertyEnd)
            : entry.NameProperty < entry.OtherProperty && afterComma >= 0 ? (entry.NameProperty, afterComma)
            : entry.NameProperty < entry.OtherProperty ? (entry.NameProperty, entry.OtherProperty)
            : (entry.OtherPropertyEnd, entry.NamePropertyEnd);

        byte[] body = Replace(bytes[entry.Start..entry.End], from - entry.Start, to - entry.Start, "");
        // It sat inside the array, indented, and is shown on its own
        return Dedent(Encoding.UTF8.GetString(body), IndentOfLine(bytes, entry.Start)) + "\n";
    }

    /// <summary>
    /// The text with the entry of the file replaced by <paramref name="body"/> (what <see cref="GetFileBody"/> returns, as edited), or added
    /// if there is none. The comments the body has stay. Null if the text can't be edited, or the body isn't an object.
    /// </summary>
    public static string? SetFileBody(string text, string name, string body)
    {
        body = body.ReplaceLineEndings("\n");
        return Edit(text, (bytes, files) =>
        {
            int brace = OpeningBrace(body);
            if (brace < 0)
                return null;

            string afterBrace = body[(brace + 1)..];
            int firstNonSpace = afterBrace.Length - afterBrace.TrimStart().Length;
            string indent = afterBrace[..firstNonSpace].Contains('\n')
                ? afterBrace[(afterBrace.LastIndexOf('\n', firstNonSpace - 1) + 1)..firstNonSpace]
                : "    ";

            // Comments above the opening brace would end up between the entries, where the editor of the file doesn't show them (it shows the
            // object).
            // They go inside it instead, on lines of their own (what follows a "//" on its line would be part of the comment).
            string leading = body[..brace].Trim();
            if (leading.Length > 0)
            {
                string rest = afterBrace[..firstNonSpace].Contains('\n') ? afterBrace : "\n" + indent + afterBrace.TrimStart();
                afterBrace = "\n" + indent + leading.Replace("\n", "\n" + indent) + rest;
                firstNonSpace = 1;
            }

            // The name goes first inside the object, laid out the way the object is
            bool hasOthers = HasProperties(body);
            string nameProperty = $"\"name\": {Quote(name)}{(hasOthers ? "," : "")}";
            string inserted = afterBrace[..firstNonSpace].Contains('\n') ? "\n" + indent + nameProperty : " " + nameProperty;
            string entry = ("{" + inserted + (hasOthers || firstNonSpace > 0 ? "" : " ") + afterBrace).TrimEnd();

            // A new entry is indented by Insert; one that is replaced stays where it is
            return FindEntry(files, name) is { } existing
                ? Replace(bytes, existing.Start, existing.End, entry.Replace("\n", "\n" + IndentOfLine(bytes, existing.Start)))
                : Insert(bytes, files, entry);
        });
    }

    /// <summary>
    /// The text with a property of the file's entry set to <paramref name="rawValue"/> (JSON), the entry made if there is none (one that
    /// changes nothing else). Null if the text can't be edited.
    /// </summary>
    public static string? SetFileProperty(string text, string name, string key, string rawValue)
    {
        string body = GetFileBody(text, name) ?? "{}";
        return SetProperty(body, key, rawValue) is { } changed ? SetFileBody(text, name, changed) : null;
    }

    /// <summary>The text without those properties of the file's entry (unchanged if it has none of them, or no entry).</summary>
    public static string? RemoveFileProperties(string text, string name, IReadOnlyCollection<string> keys)
    {
        if (GetFileBody(text, name) is not { } body)
            return FileNames(text) is null ? null : text;
        // (Rewritten only if it had any: the entry stays laid out as it is)
        return RemoveProperties(body, keys) is { } changed ? changed == body ? text : SetFileBody(text, name, changed) : null;
    }

    /// <summary>
    /// The object (its text) with the property set to <paramref name="rawValue"/> (JSON): its value replaced if it is there, whatever it is,
    /// otherwise the property added first, laid out like the others. Null if it isn't an object.
    /// </summary>
    public static string? SetProperty(string objectText, string key, string rawValue)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(objectText);
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return null;

            int open = (int)reader.TokenStartIndex;
            int firstProperty = -1;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (firstProperty < 0)
                    firstProperty = (int)reader.TokenStartIndex;
                bool isKey = reader.ValueTextEquals(key);
                _ = reader.Read();
                int valueStart = (int)reader.TokenStartIndex;
                reader.Skip();
                if (isKey)
                    return Encoding.UTF8.GetString(Replace(bytes, valueStart, (int)reader.BytesConsumed, rawValue));
            }
            if (reader.TokenType != JsonTokenType.EndObject)
                return null;

            string property = $"\"{key}\": {rawValue}";
            string inserted = firstProperty < 0 ? " " + property + " "
                : StartsLine(bytes, firstProperty) ? "\n" + IndentOfLine(bytes, firstProperty) + property + ","
                : " " + property + ",";
            return Encoding.UTF8.GetString(Replace(bytes, open + 1, open + 1, inserted));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The object (its text) without those properties, with the commas that belong to them. Null if it isn't an object.</summary>
    public static string? RemoveProperties(string objectText, IReadOnlyCollection<string> keys)
    {
        for (;;)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(objectText);
            (int From, int To)? removed = null;
            try
            {
                Utf8JsonReader reader = new(bytes, ReaderOptions);
                if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                    return null;

                // (Where the value before ended, for the comma before the last property)
                int previousEnd = -1;
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    int start = (int)reader.TokenStartIndex;
                    bool isKey = false;
                    foreach (string key in keys)
                        isKey |= reader.ValueTextEquals(key);
                    _ = reader.Read();
                    reader.Skip();
                    int end = (int)reader.BytesConsumed;
                    if (isKey)
                    {
                        // The comma after it goes with it; the last one takes the comma before it along instead
                        int afterComma = AfterSeparator(bytes, end);
                        removed = afterComma >= 0 ? (start, afterComma) : previousEnd >= 0 ? (previousEnd, end) : (start, end);
                        break;
                    }
                    previousEnd = end;
                }
                if (removed is null && reader.TokenType != JsonTokenType.EndObject)
                    return null;
            }
            catch (JsonException)
            {
                return null;
            }

            if (removed is not var (from, to))
                return objectText;
            // One at a time: the positions of the others change
            objectText = Encoding.UTF8.GetString(Replace(bytes, from, to, ""));
        }
    }

    // ---- Where things are

    private static string? Edit(string text, Func<byte[], FilesSpan, byte[]?> edit)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (Find(bytes) is not { } files)
            return null;

        byte[]? edited = edit(bytes, files);
        return edited is null ? null : Encoding.UTF8.GetString(edited);
    }

    private static EntrySpan? FindEntry(FilesSpan files, string name)
        => files.Entries.FirstOrDefault(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Finds the <c>files</c> array of the root object and each entry of it. Null if the text isn't valid JSON or has no such array.
    /// </summary>
    private static FilesSpan? Find(byte[] json)
    {
        try
        {
            Utf8JsonReader reader = new(json, ReaderOptions);
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
                    continue;

                bool isFiles = reader.ValueTextEquals(ConfigParser.FilesKey);
                _ = reader.Read();
                if (!isFiles)
                {
                    reader.Skip();
                    continue;
                }

                return reader.TokenType == JsonTokenType.StartArray ? ReadFilesArray(ref reader) : null;
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static FilesSpan? ReadFilesArray(ref Utf8JsonReader reader)
    {
        int arrayStart = (int)reader.TokenStartIndex;
        List<EntrySpan> entries = [];
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                return null;

            int start = (int)reader.TokenStartIndex;
            string? name = null;
            int nameProperty = -1, nameEnd = -1, nameValue = -1, nameValueEnd = -1, other = -1, otherEnd = -1;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                int propertyStart = (int)reader.TokenStartIndex;
                bool isName = reader.ValueTextEquals(ConfigParser.NameKey);
                _ = reader.Read();
                int valueStart = (int)reader.TokenStartIndex;
                if (isName && reader.TokenType == JsonTokenType.String)
                {
                    name = reader.GetString();
                    (nameProperty, nameEnd, nameValue, nameValueEnd) = (propertyStart, (int)reader.BytesConsumed, valueStart,
                        (int)reader.BytesConsumed);
                }
                else
                {
                    reader.Skip();
                    (other, otherEnd) = (propertyStart, (int)reader.BytesConsumed);
                }
            }

            entries.Add(new EntrySpan(name, start, (int)reader.BytesConsumed, nameProperty, nameEnd, nameValue, nameValueEnd, other, otherEnd));
        }

        return reader.TokenType == JsonTokenType.EndArray ? new FilesSpan(arrayStart, (int)reader.TokenStartIndex, entries) : null;
    }

    // ---- Changing it

    private static byte[] Replace(byte[] bytes, int from, int to, string replacement)
    {
        byte[] inserted = Encoding.UTF8.GetBytes(replacement);
        byte[] result = new byte[bytes.Length - (to - from) + inserted.Length];
        bytes.AsSpan(0, from).CopyTo(result);
        inserted.CopyTo(result, from);
        bytes.AsSpan(to).CopyTo(result.AsSpan(from + inserted.Length));
        return result;
    }

    /// <summary>
    /// Adds the entry (which may span lines, indented from its own first line) after the last one, on a line of its own if the others are
    /// (otherwise next to them).
    /// </summary>
    private static byte[] Insert(byte[] bytes, FilesSpan files, string entry)
    {
        if (files.Entries.Count > 0)
        {
            EntrySpan last = files.Entries[^1];
            if (!StartsLine(bytes, last.Start))
                return Replace(bytes, last.End, last.End, ", " + entry);

            string indent = IndentOfLine(bytes, last.Start);
            return Replace(bytes, last.End, last.End, ",\n" + indent + entry.Replace("\n", "\n" + indent));
        }

        // Nothing in it yet: the entry goes on its own line, with the bracket that closes the array below it. Comments (all that can be in it)
        // stay behind the entry, which is the only one: no comma.
        string arrayIndent = IndentOfLine(bytes, files.ArrayStart);
        string inner = arrayIndent + "    ";
        string indented = inner + entry.Replace("\n", "\n" + inner);
        return HoldsOnlySpace(bytes, files.ArrayStart + 1, files.ArrayEnd)
            ? Replace(bytes, files.ArrayStart + 1, files.ArrayEnd, "\n" + indented + "\n" + arrayIndent)
            : Replace(bytes, files.ArrayStart + 1, files.ArrayStart + 1, "\n" + indented);
    }

    private static bool HoldsOnlySpace(byte[] bytes, int from, int to)
        => bytes[from..to].All(b => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n');

    /// <summary>Whether the text is an object with nothing in it, not even a comment.</summary>
    public static bool IsEmptyObject(string text)
        => text.Trim() is ['{', .. string inside, '}'] && string.IsNullOrWhiteSpace(inside);

    /// <summary>Whether the object (its text) has any property; what isn't an object has none.</summary>
    private static bool HasProperties(string objectText)
    {
        try
        {
            Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(objectText), ReaderOptions);
            return reader.Read() && reader.TokenType == JsonTokenType.StartObject && reader.Read() && reader.TokenType == JsonTokenType.PropertyName;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// If a comma follows the position (with nothing but white space in between): the position after it and the white space behind it.
    /// Otherwise -1: a comment in between, or no comma because nothing follows.
    /// </summary>
    private static int AfterSeparator(byte[] bytes, int position)
    {
        int i = position;
        while (i < bytes.Length && bytes[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            i++;
        if (i >= bytes.Length || bytes[i] != ',')
            return -1;

        i++;
        while (i < bytes.Length && bytes[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            i++;
        return i;
    }

    /// <summary>The white space the line with the position starts with.</summary>
    private static string IndentOfLine(byte[] bytes, int position)
    {
        int lineStart = position;
        while (lineStart > 0 && bytes[lineStart - 1] != '\n')
            lineStart--;

        int end = lineStart;
        while (end < bytes.Length && bytes[end] is (byte)' ' or (byte)'\t')
            end++;

        return Encoding.UTF8.GetString(bytes[lineStart..end]);
    }

    /// <summary>Whether nothing but white space is before the position on its line.</summary>
    private static bool StartsLine(byte[] bytes, int position)
    {
        int i = position;
        while (i > 0 && bytes[i - 1] is (byte)' ' or (byte)'\t')
            i--;
        return i == 0 || bytes[i - 1] == '\n';
    }

    /// <summary>Takes up to <paramref name="indent"/> of white space off the start of every line but the first.</summary>
    private static string Dedent(string text, string indent)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (int i = 1; i < lines.Length; i++)
            lines[i] = lines[i].StartsWith(indent, StringComparison.Ordinal) ? lines[i][indent.Length..] : lines[i].TrimStart();
        return string.Join('\n', lines);
    }

    /// <summary>
    /// The index of the first character of the body that is not white space or a comment, if that is an opening brace; otherwise -1.
    /// </summary>
    private static int OpeningBrace(string body)
    {
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return -1;

            // The reader works on bytes, the text on characters: only the part before the brace is needed to tell them apart
            return Encoding.UTF8.GetString(bytes, 0, (int)reader.TokenStartIndex).Length;
        }
        catch (JsonException)
        {
            return -1;
        }
    }
}
