using Notes.Features.Keywords;
using Notes.Features.Passwords;
using Notes.Features.Permissions;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Configuration;

/// <summary>
/// The texts of the configurations and the permissions, which only those who may open them see: what is wrong with one
/// (<see cref="ConfigParser"/>, <see cref="PermsParser"/>, <see cref="Migrations.ConfigMigrator"/>, <see cref="Principal"/>), what saving it
/// says (<see cref="ConfigHandler"/>, <see cref="PermsHandler"/>), and what each setting means in the editor (<see cref="ConfigSchema"/>,
/// <see cref="PermsSchema"/>). What can be wrong with either is worded for both ("it", "this text"). A site with texts of its own
/// derives from this class and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>. An error starts
/// with where it is in the file (<c>perms.rwAllow</c>), which is passed in as it is, as are the names of the settings. What is wrong with JSON
/// in general, and with the options of a configuration, is in <see cref="OptionTexts"/>, which this class derives from.
/// </summary>
public class ConfigTexts : OptionTexts
{
    /// <summary>The texts of the app itself, for what has none of the site's at hand (the parsing of a configuration for its value only).</summary>
    public static new ConfigTexts Default { get; } = new();

    // What is wrong with a configuration

    public virtual string NotAVersion(string where) => $"{where}: must be a version like \"1.0.0\" (major.minor.patch).";
    /// <summary>Where is "" for the whole configuration.</summary>
    public override string NotAnObject(string where) => where == "" ? "The text must be an object." : base.NotAnObject(where);
    public override string Empty => "The text is empty.";
    public override string TooLong => "The text is too long.";
    public virtual string NotAFileName(string where, string name) => $"{where}: '{name}' is not a name a file can have.";
    public virtual string FileTwice(string where, string name) => $"{where}: '{name}' is there more than once.";
    public virtual string NoSuchFile(string where, string name) => $"{where}: there is no file '{name}' in this folder.";

    /// <summary>All users may not be in a list that lets them change something, as those who are not logged in may not.</summary>
    public virtual string EveryoneMayNotChange(string where)
        => $"{where}: '{Principal.Everyone}' (all users, including those who are not logged in) can't be in this list, as they may not change "
            + $"anything. Use '{Principal.LoggedIn}' for all who are logged in.";

    public virtual string NotPrincipals(string where) => $"{where}: must be an array of principals.";
    public virtual string PrincipalTwice(string where, string principal) => $"{where}: '{principal}' is in this list more than once.";

    public virtual string InExclusiveLists(string where, string principal, string list, string otherList)
        => $"{where}: '{principal}' is in both {list} and {otherList}, which exclude each other.";

    // What is wrong with a password

    public virtual string PasswordAndHash(string passwordWhere, string hashWhere)
        => $"{passwordWhere}: can't be given together with {hashWhere}. A new password replaces the hash of the old one when it is saved.";

    public virtual string PasswordNotSaved(string where, string hashWhere)
        => $"{where}: a password can only be set in the editor of the configuration, which keeps nothing but its hash ({hashWhere}). It "
            + "was written into the file in another way.";

    public virtual string NotAPassword(string where, PasswordProblem problem) => problem switch
    {
        PasswordProblem.Empty => $"{where}: is empty. null for no password.",
        PasswordProblem.TooLong => $"{where}: is longer than {PasswordHashing.MaxBytes} bytes (UTF-8), more than is read of a password. A "
            + "character outside of ASCII (an umlaut, an emoji) takes 2 to 4 bytes.",
        _ => $"{where}: must not have control characters in it."
    };

    public virtual string NotAPasswordHash(string where, string passwordWhere)
        => $"{where}: is not the hash of a password as the app makes them. A new password is set with {passwordWhere}.";

    // What is wrong with the archive

    public virtual string NotAFiletype(string where) => $"{where}: must be \"7z\" or \"zip\".";
    public virtual string NotACompressionLevel(string where, int max) => $"{where}: must be a whole number from 0 (none) to {max} (most).";

    public virtual string EncryptionOffNeedsPassword
        => "archive.encrypted: to turn encryption off, type the folder's password into \"password\" (in place of \"passwordHash\"): the "
           + "archives are opened with it. It is saved as the hash it had. Nothing was saved.";

    public virtual string EncryptionOffWrongPassword
        => "archive.encrypted: that is not the folder's password, so its archives can't be opened, and encryption stays on. Nothing was saved.";

    public virtual string EncryptionOnNeedsPassword
        => "archive.encrypted: the folder's password is needed to encrypt its archives. Type it into \"password\" (in place of "
           + "\"passwordHash\"), or unlock the folder again. Nothing was saved.";

    public virtual string UnlockBeforePasswordChange
        => "The archives are encrypted with the old password, which is needed to change it: unlock the folder (or the folders below it "
           + "that are encrypted) first. Nothing was saved.";

    public virtual string CantUnzipEncryptedNow
        => "The encrypted archives couldn't be unzipped right now (in use, or damaged). Nothing was saved; try again.";

    /// <summary>Archives that are there can't be opened with the folder's password (the typed one, or the one it has).</summary>
    /// <param name="folders">In quotes and with commas, as in every list below (<see cref="ConfigForUsers.Named(System.Security.Claims.ClaimsPrincipal, IEnumerable{string})"/>).</param>
    public virtual string ArchivesWithAnotherPassword(string folders)
        => "archive.encrypted: the archive in these folders is encrypted with another password, or damaged: " + folders
           + ". Type the password it was encrypted with into \"password\". Nothing was saved.";

    /// <summary>Archives that are there are encrypted, but archiving was turned on without encryption.</summary>
    public virtual string ArchivesAreEncrypted(string folders)
        => "archive.encrypted: the archive in these folders is encrypted, or damaged: " + folders
           + ". Set encrypted to true, and type the password it was encrypted with into \"password\". Nothing was saved.";

    /// <summary>In place of the names in such a list that the user may not know of.</summary>
    public virtual string EntriesNotNamed => "entries you can't see";

    public virtual string EncryptedNeedsPassword(string where, string passwordKey)
        => $"{where}: the archive is encrypted with the folder's password, and it has none. Set \"{passwordKey}\" too.";

    // What is wrong with keywords

    public virtual string NotAKeyword(string where, int maxLength)
        => $"{where}: must be a text of at most {maxLength} characters without spaces, control or invisible characters and / \\ * : | [ ] ( ) < > ` # $.";

    public virtual string NotAKeywordPrefix(string where, int maxLength)
        => NotAKeyword(where, maxLength) + " \"\" for no prefix.";

    public virtual string KeywordTwice(string where, string name) => $"{where}: '{name}' is a keyword of this entry already.";

    public virtual string NotAKeywordType(string where, IEnumerable<string> types)
        => $"{where}: must be one of {string.Join(", ", types.Select(type => $"\"{type}\""))}.";

    public virtual string NotAColor(string where, bool orNull)
        => $"{where}: must be a color as \"#rrggbb\" (\"#1a7f37\")" + (orNull ? ", or null." : ".");

    public virtual string TooManyItems(string where, int max) => $"{where}: has more than {max} items.";

    public virtual string NotAKeywordSource(string where)
        => $"{where}: must be the path of a directory, from the root (\"/people\") or from this one (\".\", \"./terms\", \"../people\").";

    /// <summary>The same for a directory that is there but that the user may not open.</summary>
    public virtual string KeywordSourceNotFound(string where, string path) => $"{where}: there is no directory '{path}' that you may open.";

    // What is wrong with a principal (u:alice, g:team, …)

    public virtual string NotAPrincipal(string text)
        => $"'{text}' is not a principal. Write u:<user name>, g:<group>, r:<role>, a for all users or l for all users who are logged in.";

    public virtual string SpacesAroundName(string text) => $"'{text}' must not have spaces around the name, or control characters in it.";

    /// <summary>With the start of the principal only, as it is too long to show.</summary>
    public virtual string PrincipalTooLong(string start) => $"'{start}...' is too long.";

    // The version of the format

    public virtual string VersionRequired(string versionKey, string current)
        => $"version: is required. Write \"{versionKey}\": \"{current}\" (the version of this app's format) as the first property.";

    public virtual string VersionTooNew(string version, string current)
        => $"version: {version} is newer than the {current} that this app reads, so it can't be used. Was it written by a newer version of the app?";

    public virtual string CantBeMigrated => "version: can't be brought up to date, as the rest is not valid.";

    public virtual string MigrationFailed(string? toVersion, string why)
        => $"version: could not be migrated to {toVersion ?? "the current version"}: {why}";

    // Saving and showing a configuration

    public virtual string CantBeRead => "The files with the settings of this folder can't be read by the server.";

    public virtual string ReadOnly => "You may see this configuration, but not change it. Nothing was saved.";

    /// <summary>A configuration from before the permissions had a file of their own was pasted into the editor.</summary>
    public virtual string PermsHaveTheirOwnFile(string versionKey, string current)
        => $"perms: the permissions are no longer part of the configuration (since version 2.3.0), but have a file of their own, .perms.json, "
           + $"which admins edit with the shield button. Remove every \"{PermsParser.PermsKey}\" and set \"{versionKey}\" to \"{current}\". Nothing was saved.";

    /// <summary>The same for the keywords.</summary>
    public virtual string KeywordsHaveTheirOwnFile(string versionKey, string current)
        => $"keywords: they are no longer part of the configuration (since version 2.6.0), but have a file of their own, .keywords.json. Remove "
           + $"every \"{ConfigText.OldIncludeFromKey}\", \"{ConfigText.OldDefaultKey}\" and \"{KeywordsParser.KeywordsKey}\" and set \"{versionKey}\" to \"{current}\". Nothing was saved.";

    /// <summary>Turning on onLowestLevel changes the configurations of all folders below.</summary>
    public virtual string LowestLevelNeedsAllBelow
        => "archive.onLowestLevel: this changes the configuration of every folder below, and there is one whose configuration you may not "
           + "change. Nothing was saved.";

    /// <summary>Above what is wrong with it (which follows on the next lines).</summary>
    public virtual string SavedIsInvalid
        => "The saved configuration of this folder is not valid. Until it is fixed, only admins have access to everything under it.";

    /// <summary>The same for the permissions.</summary>
    public virtual string SavedPermsAreInvalid
        => "The saved permissions of this folder are not valid. Until they are fixed, only admins have access to everything under it.";

    public virtual string NotUtf8 => "The text isn't valid UTF-8. Nothing was saved.";
    public virtual string CantBeWritten => "It could not be saved: the server can't write it.";

    /// <summary>Above what is wrong (which follows on the next lines).</summary>
    public virtual string FilesNotAdded => "The entries for the files of this folder could not be added to what was sent, so nothing was saved.";

    /// <summary>A password may only be changed or removed by whoever knows it (admins too).</summary>
    public virtual string PasswordChangeNeedsUnlock(string display)
        => $"The password of '{display}' can only be changed or removed while '{display}' is unlocked. Nothing was saved.";

    /// <summary>After why something is refused.</summary>
    public virtual string NothingSaved => "Nothing was saved.";

    public virtual string CantUnarchiveNow
        => "Archiving can't be turned off right now: something in the folder is in use. Nothing was saved; try again.";

    /// <summary>
    /// A configuration that was answered as saved, but was put back as turning archiving off didn't work: told where its user is by then.
    /// </summary>
    /// <param name="why">What the answer would have said (<see cref="CantUnarchiveNow"/> and the like).</param>
    public virtual string PutBack(string address, string why) => $"The configuration of {address} is as it was before. {why}";

    public virtual string UnarchivingCancelled => "Turning archiving off was cancelled. Nothing was saved.";

    /// <summary>Turning archiving off failed for another reason than something in use (its archive can't be read, the disk is full).</summary>
    public virtual string CouldNotUnarchive
        => "Archiving couldn't be turned off: what is in the folder couldn't be put back (the log says why). Nothing was saved.";

    /// <summary>Files next to the archive on the server have the names of what is in it.</summary>
    public virtual string CantUnarchiveOver(string names)
        => "Archiving can't be turned off: these are in the archive, but also next to it on the server: " + names
           + ". Rename or move those next to it on the server first. Nothing was saved.";

    /// <summary>onLowestLevel would archive folders below whose password then couldn't be checked by the app alone.</summary>
    public virtual string LowestLevelWithPasswords(string protectedEntries)
        => "archive.onLowestLevel: entries below have a password, which archiving them this way would get around. Remove their passwords "
           + "first, or archive them on their own: " + protectedEntries + ". Nothing was saved.";

    /// <summary>onLowestLevel over folders that are archived with settings of their own.</summary>
    public virtual string LowestLevelOverArchived(string archived)
        => "archive.onLowestLevel: folders below are archived with settings of their own. Set their archive to null (or turn it off) first: "
           + archived + ". Nothing was saved.";

    /// <summary>Saved, but archived inside an archived folder (or onLowestLevel there): nested archives only make sense with encryption.</summary>
    public virtual string ArchiveInsideArchive
        => "Saved. This folder is inside an archived folder, so what is in it is in that archive already: archiving it again only adds work "
           + "(zipping and unzipping twice). It makes sense once archives can be encrypted.";

    public virtual string CantArchiveBridge
        => "archive.enabled: the root, a bridge, or a folder with a bridge in it can't be archived. Nothing was saved.";

    public virtual string CantArchiveNow
        => "The folder can't be archived right now: something in it is in use (a file open on the server?). Nothing was saved; try again.";

    public virtual string FolderUnreadable
        => "The configuration of the folder this file is in can't be edited, as it is not valid. The configuration of the folder has to be fixed first.";

    /// <summary>Above what is wrong (which follows on the next lines).</summary>
    public virtual string FolderInvalid
        => "The configuration of the folder this file is in is not valid. The configuration of the folder has to be fixed first.";

    /// <summary>The same for the permissions (what is wrong may follow on the next lines).</summary>
    public virtual string FolderPermsInvalid
        => "The permissions of the folder this file is in are not valid. The permissions of the folder have to be fixed first.";

    // What each setting means, in the editor

    public virtual string SchemaPerms(bool isFile)
        => isFile ? "The permissions of this file." : "The permissions of this folder. Its files and subfolders that inherit get these permissions.";

    public virtual string SchemaVersion
        => "The version of the format of this file (major.minor.patch). It is kept up to date automatically, also in older files: "
            + "don't change it.";

    public virtual string SchemaGitignore
        => "Whether the files of this folder and of its subfolders are left out of the history (what a subfolder sets in its own "
            + "configuration counts there instead). Configurations, permissions and keywords are always kept.";

    public virtual string SchemaArchive
        => "Whether this folder is kept in an archive (_.7z or _.zip in it), which is unzipped while it is used and zipped again after a while. "
           + "null (below an onLowestLevel folder) uses the settings of that folder.";

    public virtual string SchemaArchiveEnabled => "true keeps the folder in an archive; false keeps it as it is.";
    public virtual string SchemaArchiveFiletype => "The format of the archive. Default 7z.";

    public virtual string SchemaArchiveCompressionLevel
        => "0 (none; for 7z, which always compresses, the least) to 3 (most, slowest). Default 2.";

    public virtual string SchemaArchiveEncrypted
        => "Encrypts the archive with the folder's password (needs one), for a 7z the names inside too. With onLowestLevel, the folders it "
           + "archives are encrypted with this folder's password. Default false.";
    public virtual string SchemaArchiveOnLowestLevel
        => "Archives only the lowest folders below (those that hold files) with these settings, instead of this one. Default false.";

    public virtual string SchemaOptions
        => "Options of this entry and of what is in it, for everyone who doesn't set otherwise in their preferences. The sliders button "
           + "(P) shows every option, its value and what it means.";

    public virtual string SchemaForcedOptions => "As options, but nobody can set otherwise, not in their preferences or the address, admins included.";

    public virtual string SchemaIncludeFrom
        => "The directories whose keywords the files here and below can use, instead of those the directory above says. null: as the directory above; []: none. "
           + "Where no directory says anything, files can use the keywords of their own directory.";

    public virtual string SchemaKeywordSourcePath => "A directory: from the root (/people), or from this one (., ./terms, ../people).";
    public virtual string SchemaKeywordSourceRecursive => "Whether the keywords of everything below it count too. Default false.";

    public virtual string SchemaKeywordDefault
        => "What the keywords of the entries in this directory have in common, where they don't say otherwise. Not for the directory's own keywords.";

    public virtual string SchemaKeywordDefaultRecursive => "Whether it is for everything below, not only what is directly in this directory. Default false.";

    public virtual string SchemaKeywordNamePrefix
        => "Put before the name of every keyword: with \"@\", the name johndoe is the keyword @johndoe. Those of several directories are put together, the outermost first.";

    public virtual string SchemaKeywords => "Names that Markdown files can mention this entry by, such as @johndoe. Each is an object with at least a name: [{ \"name\": \"@johndoe\", \"type\": \"link\" }].";
    public virtual string SchemaKeywordName => "The keyword, without the prefix that a default above puts before it. Case matters.";
    public virtual string SchemaKeywordInherit => "false leaves out everything that a default above sets, the prefix included. Default true.";

    public virtual string SchemaKeywordType
        => "How it is shown: default (a card with what is in the entry), link, or inplace (what is in the entry takes its place). Default \"default\".";

    public virtual string SchemaKeywordTitle => "The text it is shown as; null for the keyword as it is written.";
    public virtual string SchemaKeywordIncludeWhitespace => "false takes away the spaces directly before and after it when it is shown. Default true.";
    public virtual string SchemaKeywordRequireExplicitTag => "true: it only counts in angle brackets (<@johndoe>). Default false.";
    public virtual string SchemaKeywordColor => "Its color everywhere, as \"#rrggbb\": short for editorColor, previewColor and inplaceColor, each of which counts before it.";
    public virtual string SchemaKeywordEditorColor => "Its color in the editors, as \"#rrggbb\". Default green.";
    public virtual string SchemaKeywordPreviewColor => "Its color in the rendered file, as \"#rrggbb\"; null for that of the text around it. Does nothing for \"inplace\".";
    public virtual string SchemaKeywordInplaceColor => "For \"inplace\": the color of the text that is put in its place, as \"#rrggbb\"; null for that of the text around it.";

    public virtual string SchemaFiles => "The files of this folder, kept up to date automatically. A file without an entry has the settings of the folder.";

    /// <summary>The same list in the permissions.</summary>
    public virtual string SchemaPermsFiles
        => "The files of this folder, kept up to date automatically. A file without an entry has the permissions of the folder.";
    public virtual string SchemaFileName => "The name of the file.";

    /// <summary>The list of the files in the keywords.</summary>
    public virtual string SchemaKeywordsOfFiles => "The files of this directory that have keywords.";

    public virtual string SchemaPassword(bool isFile)
        => (isFile ? "Password that protects this file" : "Password that protects this folder and everything in it")
            + $", admins included; null for none. Saving keeps only its hash (passwordHash). At most {PasswordHashing.MaxBytes} bytes (UTF-8).";

    public virtual string SchemaPasswordHash
        => "Hash of the password, made when saving. Changing or removing it needs the entry unlocked; \"password\": null in its place removes it.";

    public virtual string SchemaUnzipPending
        => "Set by the app: this uploaded archive is being unzipped into a folder next to it, which then takes its place. Removing it stops that.";

    public virtual string SchemaUnzipError => "Set by the app: why this uploaded archive couldn't be unzipped. It stays a file.";

    public virtual string SchemaPrincipals => "u:<user name>, g:<group>, r:<role>, a for all users or l for all users who are logged in.";

    public virtual string SchemaChangingPrincipals
        => "u:<user name>, g:<group>, r:<role> or l for all users who are logged in. Not a: those who are not logged in may not change anything.";

    public virtual string SchemaInherit
        => "Whether those that none of the lists below mention get what the folder above (for a file: its folder) gives them. If false, they "
            + "get nothing. Only about where this entry's own permissions come from: what is inside a folder still gets the folder's permissions "
            + "if it inherits itself.";

    /// <summary>What a list of principals of the permissions gives them, by its key (<c>rwAllow</c>, …).</summary>
    public virtual string SchemaList(string key) => key switch
    {
        "rwAllow" => "May open (read) and change (write) the contents.",
        "rwReadOnly" => "May open (read) the contents, but not change them.",
        "rwDeny" => "May not open the contents. Beats rwAllow and rwReadOnly.",
        "cdAllow" => "May create entries here, and delete (also move, rename) this one.",
        "cdCreateOnly" => "May create entries here, but not delete.",
        "cdDeny" => "May neither create nor delete. Beats cdAllow and cdCreateOnly.",
        "historyAllow" => "May see earlier states (read-only), also of what was deleted, moved or renamed since. Needs read access (rw) and "
            + "this, now and at that time.",
        "historyExistingOnly" => "May see earlier states (read-only) of what exists now, not of what was deleted, moved or renamed since. Needs "
            + "read access (rw) and this, now and at that time.",
        "historyDeny" => "May not see earlier states, whatever was given at that time. Beats historyAllow and historyExistingOnly.",
        "listedAllow" => "Sees this entry in the listing of its folder. Its address works for whoever may read it, listed or not.",
        "listedDeny" => "Doesn't see this entry in the listing of its folder; it still opens by its address for whoever may read it (for "
            + "anyone else it is answered like a missing path). Beats listedAllow.",
        "configAllow" => "May open and change the configuration (.config.json; never the permissions). Needs read access (rw).",
        "configReadonly" => "May open the configuration, without the hashes of passwords, but not change it. Needs read access (rw).",
        "configDeny" => "Has no access to the configuration, as without any of the config lists. Beats configAllow and configReadonly.",
        "keywordsAllow" => "May open and change the keywords (.keywords.json): its own, and for a folder also what those in it have in common, and "
            + "whose keywords can be used here. Needs read access (rw).",
        "keywordsReadonly" => "May open the keywords, but not change them. Needs read access (rw).",
        "keywordsDeny" => "Has no access to how the keywords are set, as without any of the keywords lists. Beats keywordsAllow and "
            + "keywordsReadonly. In files, the keywords work for whoever may read the entry they are of.",
        _ => ""
    };

    /// <summary>After <see cref="SchemaPerms"/>, about the lists.</summary>
    public virtual string SchemaOneListOfEach
        => "Each principal (a user, a group, …) may be in one of the rw lists, one of the cd lists, one of the history lists, one of the listed lists, one of the config "
           + "lists and one of the keywords lists.";
}
