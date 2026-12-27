using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Configuration.Migrations;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.Operations;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders;
using Notes.Pages.ConfigEditor;
using static Notes.Features.Configuration.SettingsSaving;

namespace Notes.Features.Configuration;

/// <summary>
/// Answers <c>?config</c>: the configuration of a folder (its configuration file, as text) or of a file (its entry in the configuration file of its
/// folder, as text without its name). A GET is made into a page, a POST with the new text saves it. The caller has made sure the user may open
/// the configuration, or change it; what of it they are shown is for <see cref="ConfigForUsers"/>. The text is checked completely before anything is written (<see cref="ConfigParser"/>), and what is saved is the text as
/// it was sent, with its comments, plus the entries that the files of the folder need (and with the hash of a password in its place).
/// </summary>
/// <remarks>
/// Only the POST is an action: the GET is another view of the entry (principle 17), which the page of the entry shows (<see cref="CreateView"/>).
/// </remarks>
/// <remarks>
/// A <c>password</c> in what is sent is saved as its hash (<c>passwordHash</c>), and the editor then shows that. A password that is there may
/// only be changed or removed while the entry is unlocked, by admins too: otherwise editing the configuration would be a way around it.
/// </remarks>
public sealed class ConfigHandler(FolderConfigStore store, ConfigMigrator migrator, SettingsSaving saving, EntryLocks entryLocks,
    HistoryService history, AccessTree tree, ConfigForUsers forUsers, ConfigSchema schema, ConfigTexts texts, PasswordLocks passwordLocks, PasswordUnlocks unlocks, Config config,
    IPathService paths, ZippedFolders.ArchivedFolders archives, ZippedFolders.ArchivingReconciler reconciler,
    ZippedFolders.Problems.FolderProblemFinder problemFinder, ZippedFolders.ArchivingSwitch archivingSwitch,
    Bridges.EntryLocations locations, ArchiveEncryptionChanges encryptionChanges, Redirects.RedirectChecks redirectChecks,
    ZippedFolders.Problems.ProblemsForUsers problems, StorageOperations operations, OngoingWork ongoingWork,
    OperationNotifications notifications, ILogger<ConfigHandler> logger)
    : IEntryPostAction
{
    public const string ConfigParameter = "config";

    public string Parameter => ConfigParameter;
    public AccessNeeded Needs => AccessNeeded.ChangesConfiguration;

    // (Turning archiving off can take long, and then goes on after the answer: with the lock of the folder, which is held until all is done)
    public Task<IActionResult> PostAsync(EntryRequest request)
        => ongoingWork.RunAsync(request.Request, request.User, async going =>
        {
            using IDisposable unlocked = passwordLocks.CarryBeyondRequest(() => going.IsAnswered)();
            return await saving.SaveAsync(request, text => SaveSentFolderAsync(request.Context, request.PhysicalPath, text, going),
                text => SaveFile(request.Context, request.PhysicalPath, text));
        });

    public ConfigEditorView CreateView(ClaimsPrincipal user, string virtualPath, string physicalPath)
    {
        bool isFile = File.Exists(physicalPath);
        string folder = isFile ? Path.GetDirectoryName(physicalPath)! : physicalPath;
        string? saved = store.ReadText(folder);

        string contents;
        string defaultText;
        if (isFile)
        {
            defaultText = ConfigText.DefaultFileBody();
            // (An entry that has nothing but its name is shown as the default, whose comments say what could be in it)
            string? body = saved is null ? null : ConfigText.GetFileBody(saved, Path.GetFileName(physicalPath));
            contents = body is null || ConfigText.IsEmptyObject(body) ? defaultText : forUsers.FileShownTo(user, physicalPath, body);
        }
        else
        {
            // (A zipped folder's files are in its archive, whose own name is no file's)
            IEnumerable<string> fileNames = archives.IsZipped(folder) ? [] : FolderConfigStore.FileNamesOf(folder);
            defaultText = ConfigText.Default(forUsers.ShownNames(user, folder, fileNames), migrator.Current, store.IsLeftOutOfHistory(folder),
                store.LeavesArchiveToAbove(folder));
            contents = saved is null ? defaultText : forUsers.ShownTo(user, folder, saved);
        }

        bool isAdmin = tree.CanManageConfiguration(user);
        return new ConfigEditorView
        {
            VirtualPath = virtualPath,
            // (Where the server keeps its files is for those who run the site)
            PhysicalPath = isAdmin ? physicalPath : null,
            IsFile = isFile,
            IsReadOnly = tree.GetConfigAccess(user, physicalPath) != ConfigAccess.ReadAndWrite,
            MayLeaveOutEntries = !isFile && !isAdmin,
            Contents = contents,
            DefaultContents = defaultText,
            Schema = isFile ? schema.FileBody : schema.Folder,
            // A configuration that was saved but doesn't hold up is said so, as the folder is closed to everyone else until it does
            // (the store says why: it also knows what couldn't be migrated)
            Warning = saved is not null && store.Get(folder) is { IsInvalid: true } invalid
                ? texts.SavedIsInvalid + "\n" + ParseResult<FolderConfig>.Failed(invalid.Errors).ErrorText
                : null
        };
    }

    /// <summary>
    /// Saves the configuration of the folder (physical) with archiving turned on, as if an admin had typed that: with everything that is checked
    /// for it (<see cref="ZippedFolders.Problems.ProblemSolution.TurnOn"/>). An archive that is in it is what it holds then.
    /// </summary>
    public async Task<IActionResult> TurnArchivingOnAsync(HttpContext context, string folder)
    {
        using (await entryLocks.EnterOrRefuseAsync(folder))
        {
            // (Without a configuration: what its page would begin with)
            string text = store.ReadText(folder) ?? ConfigText.Default(FolderConfigStore.FileNamesOf(folder), migrator.Current);
            return ConfigText.SetProperty(text, "archive", "{ \"enabled\": true }") is { } changed
                ? await SaveFolderAsync(context, folder, changed)
                : Failed(StatusCodes.Status409Conflict, texts.CantArchiveNow);
        }
    }

    /// <summary>Saves what the user sent, who is answered with what they may see of what is saved.</summary>
    private async Task<IActionResult> SaveSentFolderAsync(HttpContext context, string folder, string text, OngoingWork.Work going)
    {
        IActionResult result = await SaveFolderAsync(context, folder, text, going);
        if (going.IsAnswered)
            return result;
        return result is ContentResult { Content: { } saved } ? Saved(forUsers.ShownTo(context.User, folder, saved)) : result;
    }

    /// <param name="going">Where it may go on after the answer, once the configuration is written.</param>
    private async Task<IActionResult> SaveFolderAsync(HttpContext context, string folder, string text, OngoingWork.Work? going = null)
    {
        // The files of a zipped folder are in its archive: their entries are neither checked nor added until it is unzipped
        string folderPath = Path.GetDirectoryName(store.ConfigPathOf(folder))!;
        IReadOnlySet<string>? files = archives.IsZipped(folderPath) ? null : FolderConfigStore.FileNamesOf(folder);

        // What was sent may be an older version's (pasted in, say): it is brought up to date, and then checked as the current version
        MigrationResult migrated = migrator.Migrate(text);
        if (migrated.Error is not null)
            return Failed(StatusCodes.Status400BadRequest, ParseResult<FolderConfig>.Failed([migrated.Error]).ErrorText);

        // Without a version it can't be told which one it is written for, and guessing would apply migrations to what may be up to date already
        if (migrated.From == ConfigVersions.Zero)
        {
            IReadOnlySet<string>? shownFiles = files is null ? null : forUsers.ShownNames(context.User, folder, files);
            List<string> errors = [.. ConfigParser.ParseFolder(text, shownFiles, texts, allowsPlainPasswords: true).Errors];
            if (errors.Count == 0)
                errors.Add(texts.VersionRequired(ConfigParser.VersionKey, migrator.Current.ToString()));
            return Failed(StatusCodes.Status400BadRequest, ParseResult<FolderConfig>.Failed(errors).ErrorText);
        }

        // (It is for an admin to say what becomes of permissions that come with it, not for the editor of the configuration. Keywords would be lost)
        if (migrated.SplitOff.ContainsKey(OwnFile.Permissions))
            return Failed(StatusCodes.Status400BadRequest, texts.PermsHaveTheirOwnFile(ConfigParser.VersionKey, migrator.Current.ToString()));
        if (migrated.SplitOff.ContainsKey(OwnFile.Keywords))
            return Failed(StatusCodes.Status400BadRequest, texts.KeywordsHaveTheirOwnFile(ConfigParser.VersionKey, migrator.Current.ToString()));

        // The entries the user wasn't shown are part of it as they are
        ParseResult<CompletedConfig> whole = forUsers.Complete(context.User, folder, migrated.Text, store.ReadText(folder));
        if (!whole.IsValid)
            return Failed(StatusCodes.Status400BadRequest, whole.ErrorText);
        text = whole.Value!.Text;
        // (Also one for a file that is gone, which the user could do nothing about)
        if (files is not null && whole.Value.PutBack.Count > 0)
            files = files.Concat(whole.Value.PutBack).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Archived from now on, with an archive that is there already (from a backup, say): what is in that is what the entries are for
        if (files is not null && archives.MountedAt(folderPath) is null && ArchivedFolders.ArchiveFileOf(folderPath) is not null
            && ConfigParser.ParseFolder(text, existingFiles: null, texts, allowsPlainPasswords: true).Value?.OwnArchive
                is { Enabled: true, OnLowestLevel: false })
            files = null;
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, files, texts, allowsPlainPasswords: true,
            maxPathBytes: config.Limits.MaxPathBytes);
        if (!parsed.IsValid)
            return Failed(StatusCodes.Status400BadRequest, parsed.ErrorText);
        // What redirects need to know where they are for: a short name that names an entry here, a target above the root
        string virtualFolder = locations.ToVirtualPath(folder);
        List<string> redirectProblems = [.. redirectChecks.ProblemsOf(parsed.Value!.Options, virtualFolder, ConfigParser.OptionsKey),
            .. redirectChecks.ProblemsOf(parsed.Value!.ForcedOptions, virtualFolder, ConfigParser.ForcedOptionsKey)];
        if (redirectProblems.Count > 0)
            return Failed(StatusCodes.Status400BadRequest, string.Join("\n", redirectProblems));

        FolderConfig? before = store.Get(folder).Config;
        if (RefusedPasswordChange(context, folder, before, parsed.Value!, ConfigText.FolderPassword(text)) is { } refused)
            return refused;
        if (RefusedArchiveChange(context.User, folderPath, before?.OwnArchive, parsed.Value!.OwnArchive) is { } refusedArchive)
            return refusedArchive;
        // (What it says about archiving is applied to what is on the disk, now)
        if (operations.WhyNoneMayBegin is { } switchedOff && !Equals(before?.OwnArchive, parsed.Value!.OwnArchive)
            && (before?.OwnArchive is { Enabled: true } || parsed.Value!.OwnArchive is { Enabled: true } || archives.IsArchived(folderPath)))
            return Failed(StatusCodes.Status409Conflict, switchedOff + " " + texts.NothingSaved);
        // What needs attention would be taken for what was archived, or lost with its archive
        if (TurnsArchivingOff(folderPath, before?.OwnArchive, parsed.Value!.OwnArchive) && problems.WhyNotTurnedOff(context.User, folderPath) is { } needsAttention)
            return Failed(StatusCodes.Status409Conflict, needsAttention + " " + texts.NothingSaved);
        // Encryption on or off, or a new password of an encrypted folder: its archives are unzipped first where they have to be. Refused over
        // archives that couldn't be opened afterwards
        EncryptionChange encryption = await encryptionChanges.BeforeSaveAsync(context.User, folderPath, before, parsed.Value!, text);
        if (encryption.Refusal is { } refusedEncryption)
            return Failed(encryption.Status, refusedEncryption);
        // (The password the folder has already, typed again, is saved as the hash it had, not as a new one)
        string? typedPassword = ConfigText.FolderPassword(text);
        text = encryption.KeptHash is { } keptHash
            ? ConfigText.HashPasswords(text, password => password == typedPassword ? keptHash
                  : PasswordHashing.Hash(password, config.Passwords.WorkFactor))
              ?? throw new InvalidOperationException("A configuration that was parsed can't be read for its passwords.")
            : HashPasswords(text);

        // Every file has an entry: the ones the text lacks (files that came in from outside the app) get one that changes nothing
        foreach (string name in (files ?? new HashSet<string>()).Order(StringComparer.OrdinalIgnoreCase)
                     .Where(name => parsed.Value!.FindFile(name) is null))
            text = ConfigText.AddFile(text, name) ?? text;

        // What was added must not have broken it: a configuration that doesn't hold up closes the folder to everyone but admins
        ParseResult<FolderConfig> completed = ConfigParser.ParseFolder(text, files, texts);
        if (!completed.IsValid)
        {
            logger.LogError("Adding the missing file entries made the configuration of {folder} invalid:\n{errors}", folder, completed.ErrorText);
            return Failed(StatusCodes.Status500InternalServerError,
                texts.FilesNotAdded + "\n" + completed.ErrorText);
        }

        string? textBefore = store.ReadText(folder);
        Write(context.User, folder, text);
        UnlockNewPasswords(context, folder, before, completed.Value!);

        // What is on disk follows the configurations (ArchivingReconciler.ReconcileAsync): archiving on makes what is in the folder its unzipped
        // copy, off puts it back, onLowestLevel archives the folders below that hold files. A new filetype or compressionLevel is used from the
        // next zipping on.
        if (!Equals(before?.OwnArchive, completed.Value!.OwnArchive))
        {
            // Below a folder that turns onLowestLevel on, each configuration leaves it to that one
            if (IsLowestLevel(completed.Value!.OwnArchive) && !IsLowestLevel(before?.OwnArchive))
                LeaveArchivingToAbove(context.User, folderPath);

            // (Turning it off is an operation, which the page follows by the id it sent: docs/development/storage-operations.md)
            // From here on, nothing is asked of the request if that was answered
            Guid? operationId = StorageOperations.IdNamedBy(context.Request);
            ClaimsPrincipal user = context.User;
            string shown = forUsers.ShownTo(user, folder, text);
            going?.MayBeAnswered(operationId, () => new ContentResult
                { Content = shown, ContentType = "text/plain; charset=utf-8", StatusCode = StatusCodes.Status202Accepted });
            Dictionary<string, OperationEnd> failed = await reconciler.ReconcileAsync(folderPath, operationId: operationId);
            bool wasAnswered = going is not null && await going.EndAsync();
            if (failed.GetValueOrDefault(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath))) is { } notDone)
            {
                // Nothing of the folder itself changed: neither does its configuration
                logger.LogWarning("Could not change whether {folder} is archived now", folderPath);
                if (textBefore is not null)
                    Write(user, folder, textBefore);
                _ = await reconciler.ReconcileAsync(folderPath);
                ObjectResult notSaved = NotSaved(notDone);
                // (Its editor shows it as saved: they are told wherever they are)
                if (wasAnswered)
                    await notifications.TellFailureAsync(UserClaims.IdOf(user), texts.PutBack(VirtualPaths.ToAddress(virtualFolder), (string)notSaved.Value!),
                        virtualFolder);
                return notSaved;
            }

            // Saved, but archiving inside an archived folder only adds work: what is in it is in that archive already
            if (!wasAnswered && completed.Value!.OwnArchive is { Enabled: true } && IsInsideArchivedFolder(folderPath))
                context.Response.Headers[ConfigWarningHeader] = Uri.EscapeDataString(texts.ArchiveInsideArchive);

            ObjectResult NotSaved(OperationEnd notDone)
            {
                if (notDone.Reason == OperationReason.SwitchedOff && operations.WhyNoneMayBegin is { } switchedOffMeanwhile)
                    return Failed(StatusCodes.Status409Conflict, switchedOffMeanwhile + " " + texts.NothingSaved);
                if (completed.Value!.Archive.Enabled)
                    return Failed(StatusCodes.Status409Conflict, texts.CantArchiveNow);
                return Failed(StatusCodes.Status409Conflict, notDone switch
                {
                    { Reason: OperationReason.Cancelled } => texts.UnarchivingCancelled,
                    _ when NamesTakenIn(folderPath) is { Count: > 0 } taken => texts.CantUnarchiveOver(forUsers.NamedIn(user, folderPath, taken)),
                    { Outcome: OperationOutcome.Failed, Reason: not OperationReason.InUse } => texts.CouldNotUnarchive,
                    _ => texts.CantUnarchiveNow
                });
            }
        }

        encryptionChanges.AfterSave(folderPath, encryption, completed.Value!.PasswordHash);
        // (Archiving or its password may be what solves a problem, or brings one to light)
        _ = problemFinder.LookForProblems(folderPath);
        return Saved(text);
    }

    /// <summary>What a saved configuration is answered with besides its text, if there is something about it worth knowing (URL-encoded).</summary>
    public const string ConfigWarningHeader = "X-Notes-Config-Warning";

    /// <summary>Whether a folder above the folder (physical) is archived (its unzipped copy, for one inside it).</summary>
    private bool IsInsideArchivedFolder(string folderPath)
    {
        for (string? up = locations.ParentOf(folderPath); up is not null; up = locations.ParentOf(up))
            if (archives.IsArchived(up))
                return true;
        return false;
    }

    /// <summary>What keeps archiving of the folder from being turned off (<see cref="ArchivingSwitch.NamesTakenIn"/>), as far as it can be told.</summary>
    private List<string> NamesTakenIn(string folderPath)
    {
        try
        {
            return archivingSwitch.NamesTakenIn(folderPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether the folder itself, or those below that it archives with <c>onLowestLevel</c>, may be no longer archived with what is sent.
    /// </summary>
    private bool TurnsArchivingOff(string folderPath, ArchiveSettings? before, ArchiveSettings? after)
        => before is { Enabled: true } ? after is not { Enabled: true } || after.OnLowestLevel != before.OnLowestLevel
            // (Cut off from a folder above that archived it)
            : before is null && after is { Enabled: false } && archives.IsArchived(folderPath);

    private static bool IsLowestLevel(ArchiveSettings? archive)
        => archive is { Enabled: true, OnLowestLevel: true };

    /// <summary>
    /// The answer if the change of <c>archive</c> can't be made, or null. The root, a bridge and what holds a bridge can't be archived, as their
    /// place is the configuration's (an <c>onLowestLevel</c> one can: it isn't archived itself). <c>onLowestLevel</c> can't be turned on over
    /// entries with a password (archiving them that way would get around it, see docs/administration/archived-directories.md), nor over folders
    /// archived with settings of their own.
    /// </summary>
    private ObjectResult? RefusedArchiveChange(ClaimsPrincipal user, string folderPath, ArchiveSettings? before, ArchiveSettings? after)
    {
        bool archivesItself = after is { Enabled: true, OnLowestLevel: false };
        if (archivesItself && before is not { Enabled: true, OnLowestLevel: false }
            && (locations.All.Any(location => !location.IsArchive
                    && string.Equals(location.PhysicalPath, folderPath, StringComparison.OrdinalIgnoreCase))
                || locations.HoldsBridge(folderPath)))
            return Failed(StatusCodes.Status400BadRequest, texts.CantArchiveBridge);

        if (IsLowestLevel(after) && !IsLowestLevel(before))
        {
            (List<string> below, _) = archives.DirectoriesBelow(folderPath);
            // It changes their configurations (LeaveArchivingToAbove): only for who may do that with each
            if (below.Any(directory => tree.GetConfigAccess(user, directory) != ConfigAccess.ReadAndWrite))
                return Failed(StatusCodes.Status403Forbidden, texts.LowestLevelNeedsAllBelow);
            List<string> withPasswords = [];
            List<string> archivedOnTheirOwn = [];
            foreach (string directory in below)
            {
                if (store.Get(directory).Config is not { } config)
                    continue;
                if (config.PasswordHash is not null)
                    withPasswords.Add(directory);
                withPasswords.AddRange(config.Files.Where(file => file.PasswordHash is not null)
                    .Select(file => Path.Combine(directory, file.Name)));
                if (config.OwnArchive is { Enabled: true })
                    archivedOnTheirOwn.Add(directory);
            }
            if (withPasswords.Count > 0)
                return Failed(StatusCodes.Status400BadRequest, texts.LowestLevelWithPasswords(forUsers.Named(user, withPasswords)));
            if (archivedOnTheirOwn.Count > 0)
                return Failed(StatusCodes.Status400BadRequest, texts.LowestLevelOverArchived(forUsers.Named(user, archivedOnTheirOwn)));
        }
        return null;
    }

    /// <summary>
    /// Sets <c>"archive": null</c> in the configuration of each folder below that has one (and says something else), so that the
    /// <c>onLowestLevel</c> folder decides for them; <c>{ "enabled": false }</c> set later cuts one off again. One that isn't valid is left.
    /// </summary>
    private void LeaveArchivingToAbove(ClaimsPrincipal user, string folderPath)
    {
        foreach (string directory in archives.DirectoriesBelow(folderPath).Directories)
        {
            if (store.Get(directory).Config is not { OwnArchive: not null } || store.ReadText(directory) is not { } current
                || ConfigText.SetArchiveToInherit(current) is not { } inheriting)
                continue;
            Write(user, directory, inheriting);
        }
    }

    private IActionResult SaveFile(HttpContext context, string physicalPath, string text)
    {
        ParseResult<FileEntry> parsed = ConfigParser.ParseFileBody(text, texts, allowsPlainPasswords: true);
        if (!parsed.IsValid)
            return Failed(StatusCodes.Status400BadRequest, parsed.ErrorText);

        // The entry goes into the configuration of the folder (made now if it has none), whose other entries and comments stay
        string folder = Path.GetDirectoryName(physicalPath)!;
        string name = Path.GetFileName(physicalPath);
        string folderText = store.ReadText(folder) ?? ConfigText.Default(FolderConfigStore.FileNamesOf(folder), migrator.Current, store.IsLeftOutOfHistory(folder),
            store.LeavesArchiveToAbove(folder));
        string? withPassword = ConfigText.SetFileBody(folderText, name, text);
        if (withPassword is null)
            return Failed(StatusCodes.Status409Conflict,
                texts.FolderUnreadable);

        // The password of the file is checked as part of the folder, whose other entries are as they were
        FolderConfig? before = store.Get(folder).Config;
        if (ConfigParser.ParseFolder(withPassword, existingFiles: null, texts, allowsPlainPasswords: true).Value is { } sent
            && RefusedPasswordChange(context, folder, before, sent) is { } refused)
            return refused;
        string updated = HashPasswords(withPassword);

        // What it is now must hold up as a whole. (Not whether every entry has a file: that is the folder's to say when it is saved.)
        ParseResult<FolderConfig> whole = ConfigParser.ParseFolder(updated, existingFiles: null, texts);
        if (!whole.IsValid)
            return Failed(StatusCodes.Status409Conflict,
                texts.FolderInvalid + "\n"
                + whole.ErrorText);

        Write(context.User, folder, updated);
        UnlockNewPasswords(context, folder, before, whole.Value!);
        return Saved(ConfigText.GetFileBody(updated, name) ?? text);
    }

    // ---- Passwords

    /// <summary>
    /// The passwords of the folder and of its files, each with the entry it protects (see <see cref="PasswordLocks.ProtectionsOf"/>), by the
    /// physical path of that entry.
    /// </summary>
    private Dictionary<string, Protection> ProtectionsIn(string folder, FolderConfig? config)
    {
        Dictionary<string, Protection> protections = new(StringComparer.OrdinalIgnoreCase);
        if (config is null)
            return protections;

        string folderPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        // (That of an archived folder is the folder's, as PasswordLocks has it, also while it is unzipped)
        string protectedFolder = Path.GetDirectoryName(store.ConfigPathOf(folderPath))!;
        if (config.PasswordHash is { } hash)
            protections[protectedFolder] = new Protection(protectedFolder, hash);
        foreach (FileEntry file in config.Files)
            if (file.PasswordHash is { } fileHash)
                protections[Path.Combine(folderPath, file.Name)] = new Protection(Path.Combine(folderPath, file.Name), fileHash);
        return protections;
    }

    /// <summary>
    /// The answer if what is sent changes or removes a password of an entry that isn't unlocked (a password that is only being typed counts as a
    /// change, as its hash isn't made yet); null if it doesn't. Setting a password where there was none needs nothing.
    /// </summary>
    /// <param name="typedFolderPassword">
    /// The folder's password as typed into what was sent, if it was: the right one proves it is known, as unlocking would (turning encryption
    /// off asks for it).
    /// </param>
    private ObjectResult? RefusedPasswordChange(HttpContext context, string folder, FolderConfig? before, FolderConfig sent,
        string? typedFolderPassword = null)
    {
        Dictionary<string, Protection> after = ProtectionsIn(folder, sent);
        string folderPath = Path.GetDirectoryName(store.ConfigPathOf(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))))!;
        foreach ((string path, Protection old) in ProtectionsIn(folder, before))
        {
            if (after.TryGetValue(path, out Protection? kept) && kept.Hash == old.Hash)
                continue;
            if (typedFolderPassword is not null && string.Equals(path, folderPath, StringComparison.OrdinalIgnoreCase)
                && PasswordHashing.Verify(typedFolderPassword, old.Hash))
                continue;
            if (!passwordLocks.IsUnlocked(context, old))
                return Failed(StatusCodes.Status403Forbidden, texts.PasswordChangeNeedsUnlock(paths.ToVirtualPath(path)));
        }

        return null;
    }

    /// <summary>The text with the hash of each password in place of the password (see <see cref="ConfigText.HashPasswords"/>).</summary>
    private string HashPasswords(string text)
        => ConfigText.HashPasswords(text, password => PasswordHashing.Hash(password, config.Passwords.WorkFactor))
           ?? throw new InvalidOperationException("A configuration that was parsed can't be read for its passwords.");

    /// <summary>Whoever just set a password knows it: what it protects stays unlocked for them, instead of asking for it right away.</summary>
    private void UnlockNewPasswords(HttpContext context, string folder, FolderConfig? before, FolderConfig saved)
    {
        Dictionary<string, Protection> old = ProtectionsIn(folder, before);
        foreach ((string path, Protection protection) in ProtectionsIn(folder, saved))
            if (!old.TryGetValue(path, out Protection? was) || was.Hash != protection.Hash)
                unlocks.Unlock(context, protection);
    }

    /// <summary>Writes the folder's configuration file, which the history sees as a save of it.</summary>
    private void Write(ClaimsPrincipal user, string folder, string text)
    {
        string path = store.ConfigPathOf(folder);
        history.BeforeChange(user, [path], text);
        store.WriteText(folder, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
    }
}
