using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.EntryActions;
using Notes.Features.History;
using Notes.Features.ZippedFolders;
using Notes.Pages.ConfigEditor;
using static Notes.Features.Configuration.SettingsSaving;

namespace Notes.Features.Permissions;

/// <summary>
/// Answers <c>?perms</c>, for admins only: the permissions of a folder (its <c>.perms.json</c>, as text) or of a file (its entry in the one of
/// its folder, without its name). Made into a page and saved as <see cref="ConfigHandler"/> does it for the configuration: the text is checked
/// completely before anything is written, and saved as it was sent, plus the entries that the files of the folder need.
/// </summary>
public sealed class PermsHandler(FolderConfigStore store, PermsMigrator migrator, SettingsSaving saving, HistoryService history,
    PermsSchema schema, ConfigTexts texts, ArchivedFolders archives, ILogger<PermsHandler> logger) : IEntryPostAction
{
    public const string PermsParameter = "perms";

    public string Parameter => PermsParameter;
    public AccessNeeded Needs => AccessNeeded.ManagesPermissions;

    public Task<IActionResult> PostAsync(EntryRequest request)
        => saving.SaveAsync(request, text => Task.FromResult(SaveFolder(request.User, request.PhysicalPath, text)),
            text => SaveFile(request.User, request.PhysicalPath, text));

    public ConfigEditorView CreateView(string virtualPath, string physicalPath)
    {
        bool isFile = File.Exists(physicalPath);
        string folder = isFile ? Path.GetDirectoryName(physicalPath)! : physicalPath;
        string? saved = store.ReadPermsText(folder);
        string defaultText = isFile ? ConfigText.DefaultPermsFileBody() : DefaultFor(folder);
        string? shown = isFile && saved is not null ? ConfigText.GetFileBody(saved, Path.GetFileName(physicalPath)) : saved;
        return new ConfigEditorView
        {
            Kind = SettingsKind.Permissions,
            VirtualPath = virtualPath,
            PhysicalPath = physicalPath,
            IsFile = isFile,
            Contents = shown ?? defaultText,
            DefaultContents = defaultText,
            Schema = isFile ? schema.FileBody : schema.Folder,
            // (The folder is closed to everyone else until they hold up)
            Warning = store.Get(folder).PermsErrors is { Count: > 0 } errors
                ? texts.SavedPermsAreInvalid + "\n" + ParseResult<FolderPerms>.Failed(errors).ErrorText
                : null
        };
    }

    private IActionResult SaveFolder(ClaimsPrincipal user, string folder, string text)
    {
        // (The files of a zipped folder are in its archive: their entries are neither checked nor added until it is unzipped)
        IReadOnlySet<string>? files = FilesIn(folder);
        MigrationResult migrated = migrator.Migrate(text);
        if (migrated.Error is not null)
            return Failed(StatusCodes.Status400BadRequest, ParseResult<FolderPerms>.Failed([migrated.Error]).ErrorText);

        ParseResult<FolderPerms> parsed = PermsParser.ParseFolder(migrated.Text, files, texts);
        if (!parsed.IsValid)
            return Failed(StatusCodes.Status400BadRequest, parsed.ErrorText);
        if (migrated.From == ConfigVersions.Zero)
            return Failed(StatusCodes.Status400BadRequest, ParseResult<FolderPerms>.Failed(
                [texts.VersionRequired(ConfigParser.VersionKey, migrator.Current.ToString())]).ErrorText);

        // Every file has an entry: those the text lacks get one that changes nothing
        text = migrated.Text;
        foreach (string name in (files ?? new HashSet<string>()).Order(StringComparer.OrdinalIgnoreCase)
                     .Where(name => parsed.Value!.FindFile(name) is null))
            text = ConfigText.AddFilePerms(text, name) ?? text;

        // What was added must not have broken them: permissions that don't hold up close the folder to everyone but admins
        ParseResult<FolderPerms> completed = PermsParser.ParseFolder(text, files, texts);
        if (!completed.IsValid)
        {
            logger.LogError("Adding the missing file entries made the permissions of {folder} invalid:\n{errors}", folder, completed.ErrorText);
            return Failed(StatusCodes.Status500InternalServerError, texts.FilesNotAdded + "\n" + completed.ErrorText);
        }

        Write(user, folder, text);
        return Saved(text);
    }

    private IActionResult SaveFile(ClaimsPrincipal user, string physicalPath, string text)
    {
        ParseResult<PermsBlock> parsed = PermsParser.ParseFileBody(text, texts);
        if (!parsed.IsValid)
            return Failed(StatusCodes.Status400BadRequest, parsed.ErrorText);

        // The entry goes into the permissions of the folder (made now if it has none), whose other entries and comments stay
        string folder = Path.GetDirectoryName(physicalPath)!;
        string name = Path.GetFileName(physicalPath);
        if (ConfigText.SetFileBody(store.ReadPermsText(folder) ?? DefaultFor(folder), name, text) is not { } updated)
            return Failed(StatusCodes.Status409Conflict, texts.FolderPermsInvalid);

        // What they are now must hold up as a whole. (Not whether every entry has a file: that is the folder's to say when it is saved.)
        ParseResult<FolderPerms> whole = PermsParser.ParseFolder(updated, existingFiles: null, texts);
        if (!whole.IsValid)
            return Failed(StatusCodes.Status409Conflict, texts.FolderPermsInvalid + "\n" + whole.ErrorText);

        Write(user, folder, updated);
        return Saved(ConfigText.GetFileBody(updated, name) ?? text);
    }

    private string DefaultFor(string folder)
        => ConfigText.DefaultPerms(FilesIn(folder) ?? new HashSet<string>(), migrator.Current);

    /// <summary>The names of the files in the folder, or null if it is zipped.</summary>
    private IReadOnlySet<string>? FilesIn(string folder)
        => archives.IsZipped(Path.GetDirectoryName(store.PermsPathOf(folder))!) ? null : FolderConfigStore.FileNamesOf(folder);

    /// <summary>Writes the folder's permissions, which the history sees as a save of them.</summary>
    private void Write(ClaimsPrincipal user, string folder, string text)
    {
        string path = store.PermsPathOf(folder);
        history.BeforeChange(user, [path], text);
        store.WritePermsText(folder, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
    }
}
