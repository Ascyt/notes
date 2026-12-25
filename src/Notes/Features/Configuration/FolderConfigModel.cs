using Notes.Features.Components.Archive;
using Notes.Features.Keywords;
using Notes.Features.Permissions;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Configuration;

// What the configuration means is specified in docs/administration/configuration.md. Keep the two in step.

/// <summary>The settings of one file of a folder, which are there by the file's name only (so also for a name that is about to be created).</summary>
/// <param name="PasswordHash">The hash of the file's password (see <see cref="Passwords.PasswordHashing"/>), or null if it has none.</param>
public sealed record FileEntry(string Name, string? PasswordHash = null)
{
    /// <summary>An uploaded archive that is to be unzipped into a folder next to it (see <see cref="Components.Upload.UploadedArchiveUnzipper"/>).</summary>
    public bool UnzipPending { get; init; }

    /// <summary>Why unzipping it failed, or null. It stays a file then.</summary>
    public string? UnzipError { get; init; }

    /// <summary>The file's own <c>options</c> (docs/preferences/layers.md); <c>{}</c> where it has none.</summary>
    public OptionsBlock Options { get; init; } = OptionsBlock.Empty;

    /// <summary>The file's own <c>forcedOptions</c>; <c>{}</c> where it has none.</summary>
    public OptionsBlock ForcedOptions { get; init; } = OptionsBlock.Empty;

    /// <summary>Whether anyone set anything for the file. (How its unzipping goes is only noted here by the app.)</summary>
    public bool SetsSomething => PasswordHash is not null || !Options.IsEmpty || !ForcedOptions.IsEmpty;
}

/// <summary>
/// Whether a folder is kept in an archive (<c>_.7z</c> or <c>_.zip</c> in it), which is unzipped while it is used (see
/// docs/development/zipped-folders.md), and how it is made.
/// </summary>
/// <param name="Compression">As the archive is written; for a 7z never <see cref="ArchiveCompression.Store"/>, which it can't do.</param>
/// <param name="Encrypted">Whether it is encrypted with the folder's password.</param>
/// <param name="OnLowestLevel">
/// Whether only the lowest folders below (those that hold files) are archived, with these settings, instead of this one (see
/// <see cref="ZippedFolders.ArchiveSettingsResolver"/>).
/// </param>
public sealed record ArchiveSettings(bool Enabled, ArchiveFormat Format, ArchiveCompression Compression, bool Encrypted, bool OnLowestLevel)
{
    /// <summary>What a folder whose configuration doesn't say has: not archived.</summary>
    public static ArchiveSettings Disabled { get; } = new(false, ArchiveFormat.SevenZip, ArchiveCompression.High, false, false);
}

/// <summary>The valid content of the configuration file of one folder.</summary>

/// <param name="Gitignore">Whether the history leaves out the folder's files and what is below it (see <see cref="History.HistoryService"/>).</param>
/// <param name="PasswordHash">
/// The hash of the folder's password, which protects everything in it (see <see cref="Passwords.PasswordHashing"/>), or null if it has none.
/// </param>
/// <param name="Archive">
/// Whether the folder is kept in an archive, as its own configuration says; null if it doesn't say (<c>"archive": null</c>, or none): not
/// archived, unless a folder above archives it (<c>onLowestLevel</c>). Only <see cref="ZippedFolders.ArchiveSettingsResolver"/> tells which.
/// </param>
/// <param name="Options">The folder's <c>options</c> (docs/preferences/layers.md); <c>{}</c> where it has none.</param>
/// <param name="ForcedOptions">The folder's <c>forcedOptions</c>; <c>{}</c> where it has none.</param>
public sealed class FolderConfig(bool gitignore, IReadOnlyList<FileEntry> files, string? passwordHash = null,
    ArchiveSettings? archive = null, OptionsBlock? options = null, OptionsBlock? forcedOptions = null)
{
    public OptionsBlock Options { get; } = options ?? OptionsBlock.Empty;

    public OptionsBlock ForcedOptions { get; } = forcedOptions ?? OptionsBlock.Empty;

    /// <summary>The <c>archive</c> block as written, or null if there is none (or it is null).</summary>
    public ArchiveSettings? OwnArchive { get; } = archive;

    private readonly Dictionary<string, FileEntry> _files = files.ToDictionary(file => file.Name, StringComparer.OrdinalIgnoreCase);


    public bool Gitignore { get; } = gitignore;

    public string? PasswordHash { get; } = passwordHash;

    /// <summary><see cref="OwnArchive"/>, or <see cref="ArchiveSettings.Disabled"/> if there is none.</summary>
    public ArchiveSettings Archive { get; } = archive ?? ArchiveSettings.Disabled;

    /// <summary>
    /// Whether it sets anything for the folder itself, but for <see cref="Gitignore"/>: that is always written, so only a value that isn't that
    /// of the folder above says something.
    /// </summary>
    public bool SetsSomething => PasswordHash is not null || Archive.Enabled || !Options.IsEmpty || !ForcedOptions.IsEmpty;

    public IEnumerable<FileEntry> Files => _files.Values;

    public FileEntry? FindFile(string name)
        => _files.GetValueOrDefault(name);
}

/// <summary>What the files with the settings of a folder say: its configuration, its permissions and its keywords.</summary>
/// <param name="Config">The configuration, if there is a valid one.</param>
/// <param name="Errors">Why the <c>.config.json</c> that is there can't be used; empty if it is valid or there is none.</param>
public sealed record FolderConfigState(FolderConfig? Config, IReadOnlyList<string> Errors)
{
    /// <summary>There is none of the files: the folder says nothing, and the one above it decides.</summary>
    public static FolderConfigState Missing { get; } = new(null, []);

    /// <summary>The permissions, if there are valid ones.</summary>
    public FolderPerms? Perms { get; init; }

    /// <summary>Why the permissions that are there can't be used; empty if they are valid or there are none.</summary>
    public IReadOnlyList<string> PermsErrors { get; init; } = [];

    /// <summary>What the folder says about keywords (docs/administration/keywords.md): nothing where that can't be used, or isn't there.</summary>
    public DirectoryKeywords Keywords { get; init; } = DirectoryKeywords.None;

    /// <summary>Why the keywords that are there can't be used; empty if they are valid or there are none.</summary>
    public IReadOnlyList<string> KeywordsErrors { get; init; } = [];

    /// <summary>Whether anything is set about the keywords of a file in the folder, or of the folder itself (null). One that isn't valid counts.</summary>
    public bool HasKeywords(string? file) => KeywordsErrors.Count > 0 || Keywords.HasSome(file);

    /// <summary>There is a configuration file, but it is not valid.</summary>
    public bool IsInvalid => Errors.Count > 0;

    /// <summary>
    /// The configuration or the permissions are not valid. Nobody but admins gets anything wherever it applies: a folder is never left open
    /// because someone broke one of these files (the configuration may have said that there is a password). Keywords give nobody access, so
    /// they close nothing.
    /// </summary>
    public bool IsClosed => IsInvalid || PermsErrors.Count > 0;
}
