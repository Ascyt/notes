using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.EntryActions;
using Notes.Features.History;
using Notes.Pages.ConfigEditor;
using static Notes.Features.Configuration.SettingsSaving;

namespace Notes.Features.Keywords.Editing;

/// <summary>
/// Answers <c>?keywords</c> (docs/administration/keywords.md, The file as text): the <c>.keywords.json</c> of a directory, or the entry of a file
/// in that of its directory, without its name. Made into a page and saved as <see cref="ConfigHandler"/> does it for the configuration.
/// </summary>
public sealed class KeywordsHandler(FolderConfigStore store, KeywordsMigrator migrator, SettingsSaving saving, KeywordsEditing editing,
    KeywordsForUsers forUsers, KeywordSources sources, KeywordsFileSchema schema, EntryLocations locations, HistoryService history, Config config,
    ConfigTexts configTexts, KeywordsDialogTexts texts) : IEntryPostAction
{
    public const string KeywordsParameter = "keywords";

    public string Parameter => KeywordsParameter;
    public AccessNeeded Needs => AccessNeeded.ChangesKeywords;

    public Task<IActionResult> PostAsync(EntryRequest request)
        => saving.SaveAsync(request, text => Task.FromResult(SaveDirectory(request.User, request.PhysicalPath, text)),
            text => SaveFile(request.User, request.PhysicalPath, text));

    public ConfigEditorView CreateView(ClaimsPrincipal user, string virtualPath, string physicalPath)
    {
        bool isFile = File.Exists(physicalPath);
        string directory = isFile ? Path.GetDirectoryName(physicalPath)! : physicalPath;
        string? saved = store.ReadKeywordsText(directory);
        bool isAdmin = forUsers.SeesAll(user);
        bool isShown = isFile ? CanBeRead(saved) : isAdmin || store.Get(directory).KeywordsErrors.Count == 0;

        string defaultText = isFile ? ConfigText.DefaultKeywordsFileBody() : ConfigText.DefaultKeywords(KeywordsVersions.Current);
        string? shown = saved is null ? null
            : !isShown ? ""
            : isFile ? ConfigText.GetFileBody(saved, Path.GetFileName(physicalPath))
            : forUsers.ShownTo(user, directory, saved);
        return new ConfigEditorView
        {
            Kind = SettingsKind.Keywords,
            VirtualPath = virtualPath,
            // (Where the server keeps its files is for those who run the site)
            PhysicalPath = isAdmin ? physicalPath : null,
            IsFile = isFile,
            IsReadOnly = !isShown || !forUsers.MayChange(user, physicalPath),
            MayLeaveOutEntries = !isFile && !isAdmin,
            Contents = shown ?? defaultText,
            DefaultContents = defaultText,
            Schema = isFile ? schema.FileBody : schema.Directory,
            Warning = editing.WarningOf(user, directory, CanBeRead(saved)) is not { } warning ? null
                : isShown ? warning : warning + "\n" + texts.OnlyAdminsRepairIt
        };
    }

    private static bool CanBeRead(string? saved) => saved is null || ConfigText.HasKeywordsParts(saved, KeywordsVersions.Current);

    private IActionResult SaveDirectory(ClaimsPrincipal user, string directory, string text)
    {
        MigrationResult migrated = migrator.Migrate(text);
        if (migrated.Error is not null)
            return Refused([migrated.Error]);
        if (Parse(migrated.Text) is { IsValid: false } invalid)
            return Refused(invalid.Errors);
        if (migrated.From == ConfigVersions.Zero)
            return Refused([configTexts.VersionRequired(ConfigParser.VersionKey, migrator.Current.ToString())]);

        string? saved = store.ReadKeywordsText(directory);
        if (!forUsers.SeesAll(user) && store.Get(directory).KeywordsErrors.Count > 0)
            return Failed(StatusCodes.Status409Conflict, texts.OnlyAdminsRepairIt);
        // The entries the user wasn't shown are part of it as they are
        ParseResult<string> whole = forUsers.Complete(user, directory, migrated.Text, saved);
        if (!whole.IsValid)
            return Refused(whole.Errors);
        ParseResult<DirectoryKeywords> parsed = Parse(whole.Value!);
        if (!parsed.IsValid) // (each half is valid: too much together. What is wrong may be about files the user can't see)
            return Failed(StatusCodes.Status409Conflict, texts.NotTogether);
        IReadOnlyList<string> wrongSources = sources.ProblemsOf(user, locations.ToVirtualPath(directory), parsed.Value!, store.Get(directory).Keywords);
        if (wrongSources.Count > 0)
            return Refused(wrongSources);

        Write(user, directory, saved, whole.Value!);
        return Saved(forUsers.ShownTo(user, directory, whole.Value!));
    }

    private IActionResult SaveFile(ClaimsPrincipal user, string physicalPath, string text)
    {
        // Alone first, so that what is wrong is said by where it is in what was sent
        if (KeywordsParser.ParseFileBody(text, configTexts) is { IsValid: false } invalid)
            return Refused(invalid.Errors);

        string directory = Path.GetDirectoryName(physicalPath)!, name = Path.GetFileName(physicalPath);
        string? saved = store.ReadKeywordsText(directory);
        if (!CanBeRead(saved))
            return Failed(StatusCodes.Status409Conflict, texts.CantBeEdited);
        if (ConfigText.SetKeywordsFileBody(saved ?? ConfigText.DefaultKeywords(KeywordsVersions.Current), name, text) is not { } updated)
            return Failed(StatusCodes.Status409Conflict, texts.CantBeEdited);
        // (What was wrong before in the rest of the file is no reason to refuse this, but it must not turn off what counted)
        if (store.Get(directory).KeywordsErrors.Count == 0 && Parse(updated) is { IsValid: false } whole)
            return Failed(StatusCodes.Status409Conflict, forUsers.SeesAll(user) ? whole.ErrorText : texts.NotTogether);

        Write(user, directory, saved, updated);
        return Saved(ConfigText.GetFileBody(updated, name) ?? text);
    }

    private ParseResult<DirectoryKeywords> Parse(string text) => KeywordsParser.Parse(text, configTexts, config.Limits.MaxPathBytes);

    private static ObjectResult Refused(IReadOnlyList<string> errors)
        => Failed(StatusCodes.Status400BadRequest, ParseResult<DirectoryKeywords>.Failed(errors).ErrorText);

    /// <summary>Writes the file of the directory, which the history sees as a save of it.</summary>
    private void Write(ClaimsPrincipal user, string directory, string? saved, string text)
    {
        if (text == (saved ?? ConfigText.DefaultKeywords(KeywordsVersions.Current)))
            return;
        string path = store.KeywordsPathOf(directory);
        history.BeforeChange(user, [path], text);
        store.WriteKeywordsText(directory, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
    }
}
