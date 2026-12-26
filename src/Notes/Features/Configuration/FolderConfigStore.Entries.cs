using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;

namespace Notes.Features.Configuration;

// What the files with the settings say about the files of their folder, kept in step as those come and go
public sealed partial class FolderConfigStore
{
    /// <summary>
    /// The names of the files in the folder, which is what the entries of its configuration and permissions are for. Not the archive of an archived folder
    /// (also one that is there before archiving is turned on): its name is reserved, so an entry for it would make the configuration invalid.
    /// </summary>
    public static IReadOnlySet<string> FileNamesOf(string physicalDirectory)
        => Directory.EnumerateFiles(physicalDirectory)
            .Select(path => Path.GetFileName(path))
            .Where(name => !OwnFile.IsOwnFile(name) && !ZippedFolders.ArchivedFolder.IsArchiveFileName(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // ---- Keeping the entries in step, in all of the files. A folder without one of them stays without it, and a failure here never fails what
    // ---- was done to the files: the entry is then missing (the file has the settings of the folder) or has its old name, until it is saved.

    /// <summary>A file was created in the folder (or came into it): it gets an entry that changes nothing, unless it has one already.</summary>
    public void FileAdded(string physicalDirectory, string name)
    {
        EntriesChanged?.Invoke(Path.Combine(physicalDirectory, name));
        Update(physicalDirectory, "add", text => ConfigText.AddFile(text, name));
        UpdatePerms(physicalDirectory, "add", text => ConfigText.AddFilePerms(text, name));
    }

    /// <summary>
    /// A file is about to be renamed: its new name gets an entry like the old one before the file is moved, and <see cref="FileRenamed"/>
    /// removes the old one after. Reading doesn't wait for the locks (<see cref="EntryLocks"/>), so otherwise the file would, for a moment, be
    /// under its new name without its own entry, with the permissions of the folder, which may give more. A name that only changes in case
    /// needs nothing: one entry is for both spellings.
    /// </summary>
    public void FileRenaming(string physicalDirectory, string oldName, string newName)
    {
        if (string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase))
            return;

        // Without an entry of its own the file has the folder's permissions, under either name: an entry the new name has (left over) goes
        // (How its unzipping goes stays behind: the unzipping is of the file at its old name, and ends there)
        Update(physicalDirectory, "prepare the renaming of", text => ConfigText.GetFileBody(text, oldName) is { } body
            ? ConfigText.SetFileBody(text, newName, ConfigText.RemoveProperties(body, ConfigParser.UnzipKeys) ?? body)
            : ConfigText.RemoveFile(text, newName));
        UpdatePerms(physicalDirectory, "prepare the renaming of", text => ConfigText.GetFileBody(text, oldName) is { } body
            ? ConfigText.SetFileBody(text, newName, body)
            : ConfigText.RemoveFile(text, newName));
    }

    // ---- Unzipping an uploaded archive (Components.Upload.UploadedArchiveUnzipper): the file's entry says how it goes, so that it goes on
    // ---- after a restart and the listing can show it

    /// <summary>The file is an uploaded archive that is to be unzipped. Whether its entry says so now.</summary>
    public bool UnzipPending(string physicalDirectory, string name)
    {
        if (!EnsureExists(physicalDirectory))
            return false;
        Update(physicalDirectory, "mark the unzipping of", text => ConfigText.RemoveFileProperties(text, name, [ConfigParser.UnzipErrorKey]) is { } cleared
            ? ConfigText.SetFileProperty(cleared, name, ConfigParser.UnzipPendingKey, "true")
            : null);
        return Get(physicalDirectory).Config?.FindFile(name)?.UnzipPending == true;
    }

    /// <summary>Unzipping the file failed, for that reason: it stays a file, and its entry says why.</summary>
    public void UnzipFailed(string physicalDirectory, string name, string reason)
        => Update(physicalDirectory, "mark the failed unzipping of", text =>
            ConfigText.RemoveFileProperties(text, name, [ConfigParser.UnzipPendingKey]) is { } cleared
                ? ConfigText.SetFileProperty(cleared, name, ConfigParser.UnzipErrorKey, JsonQuote(reason))
                : null);

    /// <summary>Unzipping the file was cancelled: it is a file like any other (its entry says nothing about unzipping any more).</summary>
    public void UnzipCancelled(string physicalDirectory, string name)
        => Update(physicalDirectory, "unmark the unzipping of", text => ConfigText.RemoveFileProperties(text, name, ConfigParser.UnzipKeys));

    private static string JsonQuote(string value)
        => System.Text.Json.JsonSerializer.Serialize(value, new System.Text.Json.JsonSerializerOptions
            { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public void FileRenamed(string physicalDirectory, string oldName, string newName)
    {
        EntriesMoved?.Invoke(Path.Combine(physicalDirectory, oldName), Path.Combine(physicalDirectory, newName));
        Update(physicalDirectory, "rename", text => ConfigText.RenameFile(text, oldName, newName) is { } renamed
            ? ConfigText.RemoveFileProperties(renamed, newName, ConfigParser.UnzipKeys)
            : null);
        UpdatePerms(physicalDirectory, "rename", text => ConfigText.RenameFile(text, oldName, newName));
        // (Only now, not before the file is moved: nobody gets access by a keyword, and the two names would both have it)
        UpdateKeywords(physicalDirectory, "rename", text => HasFiles(text) ? ConfigText.RenameFile(text, oldName, newName) : text);
    }

    /// <summary>A file was deleted from the folder (or moved out of it).</summary>
    public void FileRemoved(string physicalDirectory, string name)
    {
        EntriesChanged?.Invoke(Path.Combine(physicalDirectory, name));
        Update(physicalDirectory, "remove", text => ConfigText.RemoveFile(text, name));
        UpdatePerms(physicalDirectory, "remove", text => ConfigText.RemoveFile(text, name));
        UpdateKeywords(physicalDirectory, "remove", text => HasFiles(text) ? ConfigText.RemoveFile(text, name) : text);
    }

    // ---- Passwords travel with what they protect, unlike the permissions: a copy must not be a way around one. What was copied without its
    // ---- configuration (by someone who doesn't manage it) gets one that says nothing but the password.

    /// <summary>The directory (a copy, or moved) is protected by the password with that hash, as what it came from was.</summary>
    /// <returns>Whether it is now.</returns>
    public bool DirectoryPasswordCarried(string physicalDirectory, string hash)
    {
        if (Get(physicalDirectory).Config?.PasswordHash == hash)
            return true;
        if (!EnsureExists(physicalDirectory))
            return false;
        Update(physicalDirectory, "carry the password into", text => ConfigText.SetPasswordHash(text, hash));
        return Get(physicalDirectory).Config?.PasswordHash == hash;
    }

    /// <summary>The file (a copy, or moved) is protected by the password with that hash, as what it came from was.</summary>
    /// <returns>Whether it is now.</returns>
    public bool FilePasswordCarried(string physicalDirectory, string name, string hash)
    {
        if (Get(physicalDirectory).Config?.FindFile(name)?.PasswordHash == hash)
            return true;
        if (!EnsureExists(physicalDirectory))
            return false;
        string body = "{ \"" + ConfigParser.PasswordHashKey + "\": " + System.Text.Json.JsonSerializer.Serialize(hash) + " }";
        Update(physicalDirectory, "carry the password of a file into", text => ConfigText.SetFileBody(text, name, body));
        return Get(physicalDirectory).Config?.FindFile(name)?.PasswordHash == hash;
    }

    /// <summary>
    /// Gives the folder a configuration if it has none: one that changes nothing (what the history keeps is what the folders
    /// above say). Whether it has one now.
    /// </summary>
    private bool EnsureExists(string physicalDirectory)
    {
        if (File.Exists(ConfigPathOf(physicalDirectory)))
            return true;
        try
        {
            string text = ConfigText.Default(FileNamesOf(physicalDirectory), reader.ConfigMigrator.Current, IsLeftOutOfHistory(physicalDirectory),
                LeavesArchiveToAbove(physicalDirectory));
            WriteText(physicalDirectory, text);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not give {directory} a configuration", physicalDirectory);
            return false;
        }
    }

    /// <summary>What the folders above say about <c>gitignore</c> for the folder (the nearest one that says anything), false if none does.</summary>
    public bool IsLeftOutOfHistory(string physicalDirectory)
    {
        for (string? folder = locations.ParentOf(physicalDirectory); folder is not null; folder = locations.ParentOf(folder))
            if (Get(folder).Config is { } config)
                return config.Gitignore;
        return false;
    }

    /// <summary>
    /// Whether a folder above decides about archiving the folder: the nearest one that says anything says <c>onLowestLevel</c>. A new
    /// configuration then leaves it to that one, as any other value would take the folder, and what is below it, out.
    /// </summary>
    public bool LeavesArchiveToAbove(string physicalDirectory)
    {
        for (string? folder = locations.ParentOf(physicalDirectory); folder is not null; folder = locations.ParentOf(folder))
            if (Get(folder).Config?.OwnArchive is { } archive)
                return archive is { Enabled: true, OnLowestLevel: true };
        return false;
    }

    private void Update(string physicalDirectory, string what, Func<string, string?> edit)
        => UpdateFile(ConfigPathOf(physicalDirectory), reader.ConfigMigrator, text => WriteText(physicalDirectory, text), what, edit);

    /// <summary>Done after <see cref="Update"/>, which moves the permissions out of an old configuration.</summary>
    private void UpdatePerms(string physicalDirectory, string what, Func<string, string?> edit)
        => UpdateFile(PermsPathOf(physicalDirectory), reader.PermsMigrator, text => WritePermsText(physicalDirectory, text), what, edit);

    /// <summary>As <see cref="UpdatePerms"/>. Most folders have no keywords, which is known without a look at the disk.</summary>
    private void UpdateKeywords(string physicalDirectory, string what, Func<string, string?> edit)
    {
        if (files.MayHave(physicalDirectory, OwnFile.Keywords))
            UpdateFile(KeywordsPathOf(physicalDirectory), reader.KeywordsMigrator, text => WriteKeywordsText(physicalDirectory, text), what, edit);
    }

    /// <summary>Whether the keywords (their text) have any <c>files</c>, which they needn't.</summary>
    private static bool HasFiles(string text) => ConfigText.FileNames(text) is not null;

    private void UpdateFile(string path, ConfigMigrator migrator, Action<string> write, string what, Func<string, string?> edit)
    {
        try
        {
            if (!File.Exists(path))
                return;

            // Edited as the current version has it (a file from an older one is written as the current one then)
            string text = OwnFileStore.Read(path);
            MigrationResult migrated = migrator.Migrate(text);
            if (migrated.Error is not null)
            {
                logger.LogWarning("Could not {what} a file entry in {path}: {error}", what, path, migrated.Error);
                return;
            }

            if (edit(migrated.Text) is not { } updated)
            {
                logger.LogWarning("Could not {what} a file entry in {path}: it can't be edited (is it valid?)", what, path);
                return;
            }

            if (updated != text)
                write(updated);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not {what} a file entry in {path}", what, path);
        }
    }
}
