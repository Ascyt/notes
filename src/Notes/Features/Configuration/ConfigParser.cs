using System.Text.Json;
using Notes.Features.Components.Archive;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Passwords;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Configuration;

/// <summary>The outcome of reading a configuration: the value if the text is valid, otherwise what is wrong with it.</summary>
public sealed record ParseResult<T>(T? Value, IReadOnlyList<string> Errors) where T : class
{
    public bool IsValid => Value is not null;

    public static ParseResult<T> Ok(T value) => new(value, []);

    public static ParseResult<T> Failed(IReadOnlyList<string> errors) => new(null, errors);

    /// <summary>The errors as one text, a line each, for the user.</summary>
    public string ErrorText => string.Join('\n', Errors.Select(error => "• " + error));
}

/// <summary>
/// Reads and validates the text of a configuration: JSON in which comments are allowed, and nothing else the schema
/// (docs/administration/configuration.md)
/// doesn't say. It is strict: unknown or repeated properties or a value of the wrong type are errors. A problem is never guessed away, as that
/// could open what a password should protect. The permissions are in a file of their own (<see cref="Permissions.PermsParser"/>).
/// </summary>
public static class ConfigParser
{
    /// <summary>The longest text that is read, in characters. Far more than a folder with thousands of files needs.</summary>
    public const int MaxLength = 1024 * 1024;

    public const string VersionKey = "version";
    public const string GitignoreKey = "gitignore";
    public const string FilesKey = "files";
    public const string NameKey = "name";

    /// <summary>A password as typed into the editor, which saving replaces with its hash (<see cref="PasswordHashKey"/>).</summary>
    public const string PasswordKey = "password";
    public const string PasswordHashKey = "passwordHash";

    /// <summary>
    /// A file's: an uploaded archive that is to be unzipped into a folder (true), and why that failed (see
    /// <see cref="Components.Upload.UploadedArchiveUnzipper"/>). The app writes both; neither is carried along when the file is renamed.
    /// </summary>
    public const string UnzipPendingKey = "unzipPending";
    public const string UnzipErrorKey = "unzipError";

    /// <summary>The keys of a file's entry that only say how its unzipping goes, which a rename leaves behind.</summary>
    public static readonly string[] UnzipKeys = [UnzipPendingKey, UnzipErrorKey];

    /// <summary>The options of the folder or file, and those nobody can set otherwise (docs/preferences/layers.md).</summary>
    public const string OptionsKey = "options";
    public const string ForcedOptionsKey = "forcedOptions";

    public const string ArchiveKey = "archive";
    public const string ArchiveEnabledKey = "enabled";
    public const string ArchiveFiletypeKey = "filetype";
    public const string ArchiveCompressionLevelKey = "compressionLevel";
    public const string ArchiveEncryptedKey = "encrypted";
    public const string ArchiveOnLowestLevelKey = "onLowestLevel";

    /// <summary>The highest <c>compressionLevel</c>; 0 is none (a 7z, which can't store, the least).</summary>
    public const int MaxCompressionLevel = 3;

    /// <summary>
    /// Reads the configuration of a folder: <c>{ "version": "...", "gitignore": false, "files": [ { "name": "..." } ] }</c> and what is
    /// optional in it.
    /// The version only has to be spelled right here: that it is the current one is for <see cref="Migrations.ConfigMigrator"/> to see to,
    /// before the text is read.
    /// </summary>
    /// <param name="existingFiles">
    /// The names of the files in the folder. If given, every entry of <c>files</c> must be one of them (this is what saving checks). The
    /// settings that are in force are read without it: a file that was removed from outside doesn't make its folder unusable.
    /// </param>
    /// <param name="texts">How the errors are worded: the site's, where they are shown; the app's own (<see cref="ConfigTexts.Default"/>) without.</param>
    /// <param name="allowsPlainPasswords">
    /// Whether a <c>password</c> may be there (as typed into the editor, which saving replaces with its hash). In a file that was saved it is
    /// an error: it was written there by hand, and only its hash may be kept.
    /// </param>
    /// <param name="maxPathBytes">
    /// The longest path a redirect or a directory with keywords may have (<c>Config:Limits:MaxPathBytes</c>), which saving checks; null not to check it.
    /// </param>
    public static ParseResult<FolderConfig> ParseFolder(string text, IReadOnlySet<string>? existingFiles, ConfigTexts? texts = null,
        bool allowsPlainPasswords = false, int? maxPathBytes = null)
    {
        ConfigProblems errors = new(texts);
        using JsonDocument? document = errors.Open(text);
        if (document is null)
            return ParseResult<FolderConfig>.Failed(errors);

        Dictionary<string, JsonElement>? root = errors.ReadObject(document.RootElement, "",
            [VersionKey, GitignoreKey, PasswordKey, PasswordHashKey, ArchiveKey, OptionsKey, ForcedOptionsKey,
                KeywordsParser.UseFromKey, KeywordsParser.DefaultKey, KeywordsParser.KeywordsKey, FilesKey],
            required: [GitignoreKey, FilesKey]);
        if (root is null)
            return ParseResult<FolderConfig>.Failed(errors);

        errors.CheckVersion(root);

        bool gitignore = root[GitignoreKey].ValueKind == JsonValueKind.True;
        if (root[GitignoreKey].ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            errors.Add(errors.Texts.NotABoolean(GitignoreKey));

        string? passwordHash = ParsePassword(root, "", allowsPlainPasswords, errors);
        // Optional, so that a file without it (written by hand) is still valid; every file the app writes has it (principle 21). Null (or none)
        // is not set: an "onLowestLevel" folder above may archive this one (ArchiveSettingsResolver)
        bool archiveIsSet = root.TryGetValue(ArchiveKey, out JsonElement archiveElement) && archiveElement.ValueKind != JsonValueKind.Null;
        ArchiveSettings? archive = archiveIsSet ? ParseArchive(archiveElement, errors) : ArchiveSettings.Disabled;
        // An archive is encrypted with the folder's password: without one there is nothing to encrypt it with (a password only being typed
        // counts: its hash is made when it is saved)
        bool hasPassword = passwordHash is not null
                           || (root.TryGetValue(PasswordKey, out JsonElement plain) && plain.ValueKind == JsonValueKind.String);
        if (archive is { Enabled: true, Encrypted: true } && !hasPassword)
            errors.Add(errors.Texts.EncryptedNeedsPassword(ArchiveKey + "." + ArchiveEncryptedKey, PasswordKey));
        (OptionsBlock? options, OptionsBlock? forcedOptions) = ParseOptions(root, "", OptionsPlace.Directory, errors, maxPathBytes);
        DirectoryKeywords keywords = KeywordsParser.ParseDirectory(root, errors, maxPathBytes);
        List<FileEntry> files = [];
        foreach ((string path, string? name, Dictionary<string, JsonElement> entry) in errors.ReadFiles(root[FilesKey], [NameKey, .. FileKeys],
                     required: [NameKey], existingFiles))
            if (ParseEntry(entry, name ?? "", path, errors, allowsPlainPasswords, maxPathBytes) is { } file && name is not null)
                files.Add(file);

        return errors.Count > 0 || archive is null || options is null || forcedOptions is null
            ? ParseResult<FolderConfig>.Failed(errors)
            : ParseResult<FolderConfig>.Ok(new FolderConfig(gitignore, files, passwordHash, archiveIsSet ? archive : null, options,
                forcedOptions, keywords));
    }

    /// <summary>What a file's entry may have besides its name, all of it optional.</summary>
    private static readonly string[] FileKeys = [PasswordKey, PasswordHashKey, UnzipPendingKey, UnzipErrorKey, OptionsKey, ForcedOptionsKey,
        KeywordsParser.KeywordsKey];

    private static FileEntry? ParseEntry(Dictionary<string, JsonElement> entry, string name, string path, ConfigProblems errors,
        bool allowsPlainPasswords, int? maxPathBytes)
    {
        string? passwordHash = ParsePassword(entry, path, allowsPlainPasswords, errors);
        (bool unzipPending, string? unzipError) = ParseUnzip(entry, path, errors);
        (OptionsBlock? options, OptionsBlock? forcedOptions) = ParseOptions(entry, path, OptionsPlace.File, errors, maxPathBytes);
        IReadOnlyList<Keyword> keywords = KeywordsParser.ParseKeywords(entry, path, errors);
        return options is null || forcedOptions is null ? null : new FileEntry(name, passwordHash)
        {
            UnzipPending = unzipPending, UnzipError = unzipError, Options = options, ForcedOptions = forcedOptions, Keywords = keywords
        };
    }

    /// <summary>
    /// The <c>options</c> and <c>forcedOptions</c> of an object (the root, a file's entry); <c>{}</c> where one isn't there (every file the app
    /// writes has them, principle 21). Null for one that isn't valid.
    /// </summary>
    private static (OptionsBlock? Options, OptionsBlock? Forced) ParseOptions(Dictionary<string, JsonElement> properties, string path,
        OptionsPlace place, ConfigProblems errors, int? maxPathBytes)
    {
        OptionsBlock? Parse(string key)
            => properties.TryGetValue(key, out JsonElement element)
                ? OptionsParser.Parse(element, StrictJson.Join(path, key), place, errors.Texts, errors, maxPathBytes)
                : OptionsBlock.Empty;

        return (Parse(OptionsKey), Parse(ForcedOptionsKey));
    }

    /// <summary>
    /// Reads the <c>archive</c> block: <c>enabled</c> is required, the others have the defaults of <see cref="ArchiveSettings.Disabled"/>.
    /// </summary>
    private static ArchiveSettings? ParseArchive(JsonElement element, ConfigProblems errors)
    {
        Dictionary<string, JsonElement>? properties = errors.ReadObject(element, ArchiveKey,
            [ArchiveEnabledKey, ArchiveFiletypeKey, ArchiveCompressionLevelKey, ArchiveEncryptedKey, ArchiveOnLowestLevelKey],
            required: [ArchiveEnabledKey]);
        if (properties is null)
            return null;

        string Where(string key) => ArchiveKey + "." + key;
        int before = errors.Count;
        bool? BooleanOf(string key, bool fallback)
        {
            if (!properties.TryGetValue(key, out JsonElement value))
                return fallback;
            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return value.GetBoolean();
            errors.Add(errors.Texts.NotABoolean(Where(key)));
            return null;
        }

        bool? enabled = BooleanOf(ArchiveEnabledKey, false);
        bool? encrypted = BooleanOf(ArchiveEncryptedKey, false);
        bool? onLowestLevel = BooleanOf(ArchiveOnLowestLevelKey, false);

        ArchiveFormat format = ArchiveSettings.Disabled.Format;
        if (properties.TryGetValue(ArchiveFiletypeKey, out JsonElement filetype))
        {
            if (filetype.ValueKind == JsonValueKind.String && filetype.GetString() is "7z" or "zip")
                format = filetype.GetString() == "7z" ? ArchiveFormat.SevenZip : ArchiveFormat.Zip;
            else
                errors.Add(errors.Texts.NotAFiletype(Where(ArchiveFiletypeKey)));
        }

        int level = 2;
        if (properties.TryGetValue(ArchiveCompressionLevelKey, out JsonElement levelElement)
            && !(levelElement.ValueKind == JsonValueKind.Number && levelElement.TryGetInt32(out level) && level is >= 0 and <= MaxCompressionLevel))
            errors.Add(errors.Texts.NotACompressionLevel(Where(ArchiveCompressionLevelKey), MaxCompressionLevel));

        if (errors.Count > before)
            return null;

        ArchiveCompression compression = level switch
        {
            0 => format == ArchiveFormat.SevenZip ? ArchiveCompression.Min : ArchiveCompression.Store,
            1 => ArchiveCompression.Medium,
            2 => ArchiveCompression.High,
            _ => ArchiveCompression.Max
        };
        return new ArchiveSettings(enabled!.Value, format, compression, encrypted!.Value, onLowestLevel!.Value);
    }

    /// <summary>The <c>unzipPending</c> and <c>unzipError</c> of a file's entry (false and null where they aren't there).</summary>
    private static (bool Pending, string? Error) ParseUnzip(Dictionary<string, JsonElement> properties, string path, ConfigProblems errors)
    {
        string Where(string key) => path == "" ? key : path + "." + key;
        bool pending = false;
        string? error = null;
        if (properties.TryGetValue(UnzipPendingKey, out JsonElement pendingValue))
        {
            if (pendingValue.ValueKind is JsonValueKind.True or JsonValueKind.False)
                pending = pendingValue.GetBoolean();
            else
                errors.Add(errors.Texts.NotABoolean(Where(UnzipPendingKey)));
        }
        if (properties.TryGetValue(UnzipErrorKey, out JsonElement errorValue) && errorValue.ValueKind != JsonValueKind.Null)
        {
            if (errorValue.ValueKind == JsonValueKind.String)
                error = errorValue.GetString();
            else
                errors.Add(errors.Texts.NotAString(Where(UnzipErrorKey)));
        }
        return (pending, error);
    }

    /// <summary>
    /// Checks the <c>password</c> or <c>passwordHash</c> of an object (the root, a file's entry) and returns the hash, or null if there is none
    /// (also for a password, whose hash is only made when it is saved). A password of null is none, as if it weren't there.
    /// </summary>
    private static string? ParsePassword(Dictionary<string, JsonElement> properties, string path, bool allowsPlainPasswords, ConfigProblems errors)
    {
        string Where(string key) => path == "" ? key : path + "." + key;
        bool hasPassword = properties.TryGetValue(PasswordKey, out JsonElement password) && password.ValueKind != JsonValueKind.Null;
        bool hasHash = properties.TryGetValue(PasswordHashKey, out JsonElement hash);

        if (hasPassword && hasHash)
        {
            errors.Add(errors.Texts.PasswordAndHash(Where(PasswordKey), Where(PasswordHashKey)));
            return null;
        }

        if (hasPassword)
        {
            if (password.ValueKind != JsonValueKind.String)
                errors.Add(errors.Texts.NotAString(Where(PasswordKey)));
            else if (!allowsPlainPasswords)
                errors.Add(errors.Texts.PasswordNotSaved(Where(PasswordKey), Where(PasswordHashKey)));
            else if (PasswordHashing.Check(password.GetString()!) is not PasswordProblem.None and var problem)
                errors.Add(errors.Texts.NotAPassword(Where(PasswordKey), problem));
            return null;
        }

        if (!hasHash)
            return null;
        if (hash.ValueKind != JsonValueKind.String || !PasswordHashing.IsHash(hash.GetString()!))
        {
            errors.Add(errors.Texts.NotAPasswordHash(Where(PasswordHashKey), Where(PasswordKey)));
            return null;
        }

        return hash.GetString();
    }

    /// <summary>
    /// Reads what the editor shows for a single file: the entry of the file without its name (which is the file's own, and empty in the result).
    /// </summary>
    /// <param name="texts">How the errors are worded (see <see cref="ParseFolder"/>).</param>
    /// <param name="allowsPlainPasswords">See <see cref="ParseFolder"/>.</param>
    public static ParseResult<FileEntry> ParseFileBody(string text, ConfigTexts? texts = null, bool allowsPlainPasswords = false)
    {
        ConfigProblems errors = new(texts);
        using JsonDocument? document = errors.Open(text);
        FileEntry? entry = document is not null && errors.ReadObject(document.RootElement, "", FileKeys, required: []) is { } root
            ? ParseEntry(root, "", "", errors, allowsPlainPasswords, maxPathBytes: null)
            : null;

        return errors.Count > 0 || entry is null
            ? ParseResult<FileEntry>.Failed(errors)
            : ParseResult<FileEntry>.Ok(entry);
    }
}
