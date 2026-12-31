using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Addresses;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.Create;
using Notes.Features.Components.Selection;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.HistoryViewing;
using Notes.Features.HistoryViewing.Changes;
using Notes.Features.HistoryViewing.Requests;
using Notes.Features.HistoryViewing.Views;
using Notes.Features.Keywords.Editing;
using Notes.Features.Lists;
using Notes.Features.Lists.Table;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.References.InEditor;
using Notes.Features.Passwords;
using Notes.Features.Permissions;
using Notes.Features.Preferences.OnPage;
using Notes.Features.Redirects;
using Notes.Features.ZippedFolders;
using Notes.Pages.Browse;
using Notes.Pages.ConfigEditor;
using Notes.Pages.Editor;

namespace Notes.Pages;

/// <summary>
/// The page for every file and directory. It only finds what the address points at and passes the request on to the feature
/// that answers it: the history (<see cref="HistoryRequests"/>), or the <see cref="IEntryAction"/> the query asks for. Without one, a GET
/// shows the entry.
/// </summary>
/// <remarks>
/// There is no gate in front of it: anyone may ask for anything, and what they get is decided per entry. Whatever the request, the user must
/// be allowed to know of the entry it is for (<see cref="AccessTree.IsKnown"/>); one they aren't is answered exactly like one that doesn't exist.
/// So is a path the site doesn't show (<see cref="ExposedFolders"/>), before anything else looks at it.
/// The action says what else it needs (<see cref="AccessNeeded"/>), which is checked here; everything beyond that is up to the action, see
/// docs/development/security-specification.md.
/// </remarks>
public sealed class IndexModel(Config config,
    Features.Editor.Live.LiveDocuments liveDocuments,
    Features.Markdown.MarkdownPreviews markdownPreviews,
    ExposedFolders exposed,
    EntryLocations locations,
    IPathService path,
    AccessTree tree,
    EntryActions actions,
    ConfigHandler configHandler,
    PermsHandler permsHandler,
    KeywordsHandler keywordsHandler,
    ConfigTexts configTexts,
    HistoryRequests historyRequests,
    HistoryButtons historyButtons,
    ISelectionService selectionService,
    EntryTexts texts,
    Features.Operations.StorageOperations operations,
    HistoryTexts historyTexts,
    PasswordLocks passwordLocks,
    PasswordGate passwordGate,
    ArchiveGate archiveGate,
    ArchivedFolders archivedFolders,
    Features.ZippedFolders.Problems.ProblemPages problemPages,
    Features.ZippedFolders.Problems.ProblemsForUsers problems,
    Features.Components.Upload.UploadedArchiveUnzipper unzipper,
    Features.Configuration.FolderConfigStore configs,
    SelectionStatusReader selectionStatus,
    Features.Listing.ListingArranger arranger,
    Features.Markdown.Cards.EntryCards entryCards,
    Features.Markdown.Titles.ShownTitles shownTitles,
    Features.Preferences.Resolution.EntryOptions entryOptions,
    Features.Preferences.Editing.PreferencesHandler preferencesHandler,
    ListDefinitionHandler listDefinitionHandler,
    ListDefinitionStore listDefinitions,
    ItemChecker itemChecker,
    EditorReferences editorReferences,
    ItemTables itemTables,
    Features.EntrySettings.SettingsInUseReader settingsInUse,
    Features.Keywords.Editing.KeywordsDialogTexts keywordsTexts,
    RedirectFollower redirects,
    RedirectListing redirectListing,
    Features.RecentlyOpened.RecentlyOpenedEntries recentlyOpened) : PageModel
{
    /// <summary>What shows how far an archived folder on the way to the entry got with unzipping, instead of the entry.</summary>
    public _Unzipping? Unzipping { get; private set; }

    /// <summary>What tells someone who isn't logged in that an archived folder on the way to the entry is zipped, instead of the entry.</summary>
    public _ZippedNeedsLogin? ZippedNeedsLogin { get; private set; }

    /// <summary>In a zipped archived folder, which isn't unzipped while storage operations are switched off.</summary>
    public _ZippedWhileSwitchedOff? ZippedWhileSwitchedOff { get; private set; }

    /// <summary>Why an archived folder on the way to the entry can't be opened, instead of the entry.</summary>
    public Features.ZippedFolders.Problems._FolderProblems? ClosedByProblems { get; private set; }

    public string VirtualPath { get; private set; } = "";
    public string PhysicalPath { get; private set; } = "";
    public DirectoryView? Directory { get; private set; }

    /// <summary>The title of the entry as it is now (in the title of the tab), or null where it has none set.</summary>
    public string? Title { get; private set; }
    public new FileView? File { get; private set; }

    /// <summary>The changes of a commit to a file (<c>?commit=&amp;changes</c>), instead of the file.</summary>
    public _FileChanges? FileChanges { get; private set; }

    /// <summary>
    /// The editor of the configuration (<c>?config</c>) or of the permissions (<c>?perms</c>) of the entry, instead of the entry itself.
    /// </summary>
    public ConfigEditorView? ConfigEditor { get; private set; }

    /// <summary>The definition of the list (<c>?listdef</c>), instead of the directory itself.</summary>
    public ListDefinitionEditor.ListDefinitionView? ListDefinition { get; private set; }

    /// <summary>The preferences of the entry (<c>?preferences</c>), instead of the entry itself.</summary>
    public Preferences.PreferencesView? Preferences { get; private set; }

    /// <summary>What asks for the password of a locked entry, instead of the entry.</summary>
    public _PasswordPrompt? PasswordPrompt { get; private set; }

    /// <summary>The card of the earlier state that is shown (<c>?before=</c> or <c>?commit=</c>), or null for the entries as they are.</summary>
    public _EarlierStateCard? EarlierStateCard { get; private set; }

    /// <summary>Why the page was sent here from an earlier state (<see cref="EarlierStateNotice"/>), shown as an error message.</summary>
    public string? EarlierStateMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (HasRepeatedParameter)
            return BadRequest();

        VirtualPath = VirtualPathOfRequest();
        // Not a path the site shows (or one an address of the app takes). No body, so the error page is shown instead.
        if (HasBackslash || !exposed.IsExposed(VirtualPath))
            return NotFound();
        if (AsksForUnlistedWithoutRight)
            return StatusCode(StatusCodes.Status403Forbidden);

        // The redirects in the address come before anything else, permissions included (docs/preferences/redirects.md)
        string openedPath = VirtualPath;
        string openedQuery = Request.QueryString.ToString();
        FollowedAddress followed = redirects.Follow(User, VirtualPath);
        while (true)
        {
            if (AnswerRedirect(followed, openedPath, openedQuery) is { } redirectAnswer)
                return redirectAnswer;

            // An archived folder on the way is unzipped first (and those that are stay so until this is answered)
            ArchiveGateAnswer unzip = await archiveGate.EnterAsync(HttpContext, VirtualPath, AsksForPage);
            if (unzip.Result is { } unzipAnswer)
                return unzipAnswer;
            if (unzip.Page is { } unzipping)
            {
                Unzipping = unzipping;
                Response.StatusCode = StatusCodes.Status202Accepted;
                return Page();
            }
            if (unzip.LoginNeeded is { } loginNeeded)
            {
                ZippedNeedsLogin = loginNeeded;
                Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Page();
            }

            if (unzip.WhileSwitchedOff is { } whileSwitchedOff)
            {
                ZippedWhileSwitchedOff = whileSwitchedOff;
                Response.StatusCode = StatusCodes.Status409Conflict;
                return Page();
            }

            if (unzip.Problems is { } closedByProblems)
            {
                ClosedByProblems = closedByProblems;
                Response.StatusCode = StatusCodes.Status409Conflict;
                return Page();
            }

            // What the redirects of a directory inside it say counts once it is unzipped: the rest of the address is followed again
            if (!followed.Stopped)
                break;
            FollowedAddress again = redirects.Follow(User, followed.VirtualPath, followed.LookupFrom, followed.Query);
            if (again == followed)
                break;
            followed = again;
        }

        // Earlier states have their own rules, also for paths that aren't there any more. What a password locks now is asked for first,
        // as for the entry as it is now (a state that a password locked then, and that isn't unlocked, is not shown either).
        if (HistoryRequests.IsFor(Request.Query))
        {
            (Protection? historyLock, string? historyPath) = path.ToPhysicalPath(VirtualPath) is { } existing
                ? (LockOf(existing), existing)
                : LockAboveMissing();
            if (historyLock is not null)
                return HistoryRequests.ShowsPage(Request.Query) ? AskForPassword(historyLock, historyPath!)
                    : passwordGate.Refusal(HttpContext, historyLock, historyPath!);
            // The options are those of the entry as it is now, for who may read it; otherwise they would tell of it
            if (historyPath is not null && System.IO.Path.Exists(historyPath) && tree.CanOpen(User, historyPath))
            {
                if (TakeAddressOptions(historyPath) is { } refusedHistoryOptions)
                    return refusedHistoryOptions;
                SetPageOptions(historyPath);
            }
            return ShowOrAnswer(await historyRequests.AnswerAsync(HttpContext, VirtualPath));
        }

        // Other views of the entry (its configuration, …) are no actions, but no more than one of them is asked for either
        ActionChoice<IEntryGetAction> choice = actions.Choose<IEntryGetAction>(Request.Query);
        bool asksForConfig = Request.Query.ContainsKey(ConfigHandler.ConfigParameter);
        bool asksForPerms = Request.Query.ContainsKey(PermsHandler.PermsParameter);
        bool asksForKeywords = Request.Query.ContainsKey(KeywordsHandler.KeywordsParameter);
        bool asksForPreferences = Request.Query.ContainsKey(Features.Preferences.Editing.PreferencesHandler.PreferencesParameter);
        bool asksForListDefinition = Request.Query.ContainsKey(ListDefinitionHandler.DefinitionParameter);
        int views = EntryViews.CountIn(Request.Query);
        if (choice.NamesSeveral || views > 1 || (views == 1 && choice.Action is not null))
            return BadRequest();

        // Whether the user may know of it is asked as if no password locked anything: what a password locks is asked for, not hidden. Asked
        // before whether it exists, as what is inside a locked directory tells nothing about itself.
        string? physicalPath = path.ToPhysicalPath(VirtualPath);
        if (physicalPath is null)
            return LockAboveMissing() is ({ } lockAbove, { } directoryAbove)
                ? choice.Action is null ? AskForPassword(lockAbove, directoryAbove) : passwordGate.Refusal(HttpContext, lockAbove, directoryAbove)
                : NotFound();
        if (!IsKnownBehindPasswords(physicalPath))
            return NotFound();
        if (choice.Action?.PassesPasswordLocks != true && passwordLocks.FirstLocked(physicalPath) is { } locked)
            return choice.Action is null ? AskForPassword(locked, physicalPath) : passwordGate.Refusal(HttpContext, locked, physicalPath);
        if (!System.IO.Path.Exists(physicalPath))
            return NotFound();
        PhysicalPath = physicalPath;
        // The options of the address (?lock=readonly, ?theme=dark) count for this page and what it does, once they are checked
        if (TakeAddressOptions(PhysicalPath) is { } refusedOptions)
            return refusedOptions;

        if (asksForConfig || asksForPerms || asksForKeywords)
        {
            AccessNeeded needed = asksForConfig ? AccessNeeded.SeesConfiguration : asksForPerms ? AccessNeeded.ManagesPermissions : AccessNeeded.SeesKeywords;
            if (Refusal(needed, forChange: false) is { } refused)
                return refused;
            SetPageOptions(PhysicalPath);
            ConfigEditor = asksForConfig
                ? configHandler.CreateView(User, VirtualPath, PhysicalPath)
                : asksForPerms ? permsHandler.CreateView(VirtualPath, PhysicalPath)
                : keywordsHandler.CreateView(User, VirtualPath, PhysicalPath);
            return Page();
        }

        if (asksForListDefinition)
        {
            ListDefinition = listDefinitionHandler.CreateView(User, VirtualPath, PhysicalPath);
            if (ListDefinition is null)
                return NotFound();
            SetPageOptions(PhysicalPath);
            return Page();
        }

        if (asksForPreferences)
        {
            SetPageOptions(PhysicalPath);
            Preferences = await preferencesHandler.CreateViewAsync(HttpContext, VirtualPath, PhysicalPath);
            return Page();
        }

        if (choice.Action is { } action)
        {
            return Refusal(action.Needs, forChange: false) 
                ?? await action.GetAsync(new EntryRequest(HttpContext, VirtualPath, PhysicalPath, choice.Value));
        }

        return await ShowEntryAsync();
    }

    /// <summary>
    /// Where the redirects of the address lead (docs/preferences/redirects.md, What the browser gets): the answer that sends the browser on (to
    /// another site, or with a 302 for what isn't a page), or null to answer here. A page is answered at once as the target's address would
    /// be, which <see cref="VirtualPath"/> and the request's path and query become; the page puts that address into the address bar (<see cref="_RedirectNotice"/>).
    /// </summary>
    private IActionResult? AnswerRedirect(FollowedAddress followed, string openedPath, string openedQuery)
    {
        // (A target of another site is only ever put into the Location header, never into the page)
        if (followed.OtherSite is { } otherSite)
            return Redirect(RedirectAddresses.EscapeOtherSite(otherSite));
        if (followed.LeadsNowhere)
            return NotFound();
        // (Also where only the query is the target's: a short name that leads to its own name with one. With it there already, it is answered.)
        string query = followed.Query == "" ? openedQuery : RedirectAddresses.Merge(followed.Query, openedQuery);
        if (followed.VirtualPath == VirtualPath && query == Request.QueryString.ToString())
            return null;

        // What the query asks for counts from here on as if it had been opened, so what was checked of it is checked again
        Request.QueryString = new QueryString(query);
        if (HasRepeatedParameter)
            return BadRequest();
        if (AsksForUnlistedWithoutRight)
            return StatusCode(StatusCodes.Status403Forbidden);

        string address = Request.PathBase + VirtualPaths.ToAddress(followed.VirtualPath) + query;
        if (!AsksForPage)
            return Redirect(address);

        VirtualPath = followed.VirtualPath;
        Request.Path = "/" + VirtualPath;
        _RedirectNotice.Set(HttpContext, new _RedirectNotice { From = "/" + openedPath, Address = address });
        return exposed.IsExposed(VirtualPath) ? null : NotFound();
    }

    /// <summary>
    /// The page of the entry as it is now. The root page is the one everybody may open (it carries the login button); it shows nothing of
    /// the entries to those who may not read it. Any other entry the user knows of but may not read (only logged-in users know of such) is
    /// listed in its directory, but can't be opened.
    /// </summary>
    private async Task<IActionResult> ShowEntryAsync()
    {
        EntryAccessInfo access = tree.GetAccess(User, PhysicalPath);
        if (!access.CanRead && VirtualPath != "")
            return StatusCode(StatusCodes.Status403Forbidden);

        SetPageOptions(PhysicalPath);
        EarlierStateMessage = EarlierStateNotice.Take(HttpContext) is { } notice ? historyTexts.Notice(notice) : null;
        bool isDirectory = System.IO.Directory.Exists(PhysicalPath);
        // (The root has no name of its own to show another in place of)
        Title = VirtualPath == "" ? null : entryOptions.EntryOnlyFor(User, PhysicalPath, isDirectory).Title;
        HistoryButtonState historyButton = historyButtons.For(User, PhysicalPath, access, isDirectory);
        // The toolbar's lock (its own password is unlocked) and zip (it is an archived folder, unzipped now): an archived folder's password
        // is that of the folder, while the request has its unzipped copy, so they are compared as the folders they stand for
        string ownFolder = archivedFolders.OuterOf(PhysicalPath);
        bool ownPasswordUnlocked = passwordLocks.UnlockedAlong(PhysicalPath, isDirectory)
            .Any(unlocked => string.Equals(archivedFolders.OuterOf(unlocked), ownFolder, StringComparison.OrdinalIgnoreCase));
        bool isUnzippedArchive = isDirectory && archivedFolders.MountedAt(ownFolder) is { } mounted
            && string.Equals(Path.TrimEndingDirectorySeparator(mounted.PhysicalPath), Path.TrimEndingDirectorySeparator(Path.GetFullPath(PhysicalPath)),
                StringComparison.OrdinalIgnoreCase);

        if (isDirectory)
        {
            string? userId = SelectionHandler.UserIdOf(User);
            SelectionSnapshot selection = userId is null ? SelectionSnapshot.Empty : selectionService.Get(userId);
            Directory = new DirectoryView(locations, path, tree)
            {
                VirtualPath = VirtualPath,
                PhysicalPath = PhysicalPath,
                Viewer = User,
                CanBrowse = access.CanRead,
                Passwords = passwordLocks,
                Archives = archivedFolders,
                // (Looked for now, as it is opened; the marks of what is in it are from memory)
                Problems = access.CanRead ? problemPages.Of(User, PhysicalPath) : null,
                ProblemMarks = problems,
                Unzipper = unzipper,
                Configs = configs,
                Arranger = arranger,
                Cards = entryCards,
                Titles = shownTitles,
                IsAdmin = tree.CanManageConfiguration(User),
                ConfigAccess = tree.GetConfigAccess(User, PhysicalPath),
                KeywordsAccess = tree.GetKeywordsAccess(User, PhysicalPath),
                SettingsInUse = settingsInUse.Of(User, PhysicalPath, isDirectory),
                ListDefinitionAccess = access.CanRead ? listDefinitionHandler.AccessOf(User, PhysicalPath) : ConfigAccess.None,
                ListDefinition = access.CanRead ? listDefinitions.Get(PhysicalPath) : ListDefinitionState.Missing,
                CreatesByAddress = _CreateByAddress.IsAskedFor(Request.Query),
                ShowsUnlisted = Request.Query.ContainsKey(DirectoryView.ShowUnlistedParameter),
                HistoryButton = historyButton,
                Selection = selection,
                SelectionStatus = selectionStatus.Of(User, selection),
                OwnPasswordUnlocked = ownPasswordUnlocked,
                IsUnzippedArchive = isUnzippedArchive,
                IsEncryptedArchive = isUnzippedArchive && archivedFolders.IsEncrypted(ownFolder),
                Redirects = access.CanRead ? redirectListing.Of(User, PhysicalPath, VirtualPath) : [],
                // (Known from the live connections, which only logged-in users have)
                MaxRecentlyOpened = access.CanRead && userId is not null
                    ? entryOptions.For(User, PhysicalPath, isDirectory: true).RecentlyOpened
                    : 0,
                MayHaveRecentlyOpened = userId is not null && recentlyOpened.MayHaveSome(userId, VirtualPath)
            };
            await Directory.InitAsync();
            if (access.CanRead && Directory.ListDefinition.Definition is { } definition)
            {
                Directory.ItemTable = await itemTables.OfAsync(definition, Directory.Items.Where(item => item.CanOpen).Select(item => item.Path), User,
                    Request.Host.Host);
                Directory.OrderLinks = ListingOrderLinks.Of(Directory.Order, entryOptions.WithoutAddressFor(User, PhysicalPath, isDirectory: true),
                    Request.Query);
            }
        }
        else if (System.IO.File.Exists(PhysicalPath))
        {
            string? deleteDeniedReason = tree.DeleteDeniedReason(User, PhysicalPath);
            File = new FileView
            {
                VirtualPath = VirtualPath,
                PhysicalPath = PhysicalPath,
                MaxTextBytes = config.Limits.MaxTextBytes,
                CanWrite = access.CanWrite,
                IsAdmin = tree.CanManageConfiguration(User),
                ConfigAccess = tree.GetConfigAccess(User, PhysicalPath),
                KeywordsAccess = tree.GetKeywordsAccess(User, PhysicalPath),
                SettingsInUse = settingsInUse.Of(User, PhysicalPath, isDirectory),
                MediaNeighbours = MediaEntries.IsMedia(locations.NameOf(PhysicalPath)) ? MediaEntries.NeighboursNow(User, PhysicalPath,
                    locations, tree, path, arranger) : null,
                HistoryButton = historyButton,
                EditRequested = Request.Query.ContainsKey("edit"),
                TranslationRequested = Request.Query.ContainsKey(MarkdownTranslation.Parameter),
                LiveText = () => liveDocuments.TextOfAsync(PhysicalPath),
                CheckItem = text => itemChecker.ProblemsOf(PhysicalPath, text),
                FindReferences = editorReferences.FindAsync,
                SiteHost = Request.Host.Host,
                SiteAddress = $"{Request.Scheme}://{Request.Host}",
                DeleteDeniedReason = deleteDeniedReason,
                InsertMediaDeniedReason = tree.CreateDeniedReason(User, locations.ParentOf(PhysicalPath)!),
                RenameDeniedReason = tree.RenameDeniedReason(User, PhysicalPath, deleteDeniedReason),
                OwnPasswordUnlocked = ownPasswordUnlocked,
                // (Selections are kept under the user's id, so only someone logged in has the box)
                IsSelected = SelectionHandler.UserIdOf(User) is { } selectingUser
                    ? (bool?)selectionService.Get(selectingUser).Paths.Contains(VirtualPath.Trim('/'), StringComparer.OrdinalIgnoreCase)
                    : null
            };
            await File.InitAsync(markdownPreviews, User);
        }

        return IsWithoutTranslation ? NotFound() : Page();
    }

    /// <summary>Whether Markdown for elsewhere was asked for of something that is no Markdown file.</summary>
    private bool IsWithoutTranslation => Request.Query.ContainsKey(MarkdownTranslation.Parameter) && File?.CanBeTranslated != true;

    /// <summary>Takes the options of the address for the entry (physical path); the answer if they can't be used, or null.</summary>
    private IActionResult? TakeAddressOptions(string physicalPath)
        => entryOptions.TakeAddress(HttpContext, physicalPath, System.IO.Directory.Exists(physicalPath));

    /// <summary>
    /// Makes the options of the entry (physical path) those of the page. Only once it is certain that the user is shown it: the error page of a
    /// refusal would tell of them otherwise.
    /// </summary>
    private void SetPageOptions(string physicalPath)
        => PageOptionsReader.SetEntry(HttpContext, physicalPath, System.IO.Directory.Exists(physicalPath));

    /// <summary>The page of an earlier state, or the answer that the history gave instead.</summary>
    private IActionResult ShowOrAnswer(HistoryAnswer answer)
    {
        if (answer.Page is not { } shown)
            return answer.Result!;

        EarlierStateCard = shown.Card;
        Directory = shown.Directory;
        File = shown.File;
        FileChanges = shown.FileChanges;
        return Page();
    }

    public Task<IActionResult> OnPostAsync()
        => ChangeAsync<IEntryPostAction>((action, request) => action.PostAsync(request));

    public Task<IActionResult> OnDeleteAsync()
        => ChangeAsync<IEntryDeleteAction>((action, request) => action.DeleteAsync(request));

    /// <summary>A POST or DELETE: the action the query asks for (or the default one of the method), for an entry the user may know of.</summary>
    private async Task<IActionResult> ChangeAsync<TAction>(Func<TAction, EntryRequest, Task<IActionResult>> run) where TAction : class, IEntryAction
    {
        if (HasRepeatedParameter)
            return BadRequest(texts.RepeatedParameter);

        // An earlier state can't be changed, by anyone (the same answer whatever the path, so it tells nothing about it)
        if (EarlierStateParameter.IsIn(Request.Query))
            return BadRequest(historyTexts.CantBeChanged);

        ActionChoice<TAction> choice = actions.Choose<TAction>(Request.Query);
        if (choice.NamesSeveral)
            return BadRequest(texts.MoreThanOneAction);

        VirtualPath = VirtualPathOfRequest();
        if (HasBackslash || !exposed.IsExposed(VirtualPath))
            return NotFound(texts.PathNotFound);

        // An archived folder on the way is unzipped first (and those that are stay so until this is answered)
        if ((await archiveGate.EnterAsync(HttpContext, VirtualPath, isPage: false)).Result is { } unzipAnswer)
            return unzipAnswer;

        // Whether the entry has to exist is up to the action (an upload finds out what is in the directory under the lock). Known as for a GET.
        string? physicalPath = path.ToPhysicalPath(VirtualPath);
        if (physicalPath is null && choice.Action?.PassesPasswordLocks != true && LockAboveMissing() is ({ } lockAbove, { } directoryAbove))
            return passwordGate.Refusal(HttpContext, lockAbove, directoryAbove);
        if (physicalPath is null || !IsKnownBehindPasswords(physicalPath))
            return NotFound(texts.PathNotFound);
        PhysicalPath = physicalPath;

        if (choice.Action is not { } action)
            return BadRequest(texts.NothingToBeDone);
        if (!action.PassesPasswordLocks && passwordLocks.FirstLocked(physicalPath) is { } locked)
            return passwordGate.Refusal(HttpContext, locked, physicalPath);
        if (Refusal(action.Needs, forChange: true) is { } refusal)
            return refusal;
        try
        {
            return await run(action, new EntryRequest(HttpContext, VirtualPath, PhysicalPath, choice.Value));
        }
        // (An operation holds what it needs, for longer than this waits)
        catch (EntriesBusyException e)
        {
            return new ConflictObjectResult(texts.Busy(operations.TitleFor(User, e.HeldById, tree)));
        }
    }

    /// <summary>The answer if the user lacks what the action needs beyond knowing of the entry, or null if they have it.</summary>
    /// <param name="forChange">For a POST or DELETE, whose answers say why in their body (the page's scripts show it).</param>
    private IActionResult? Refusal(AccessNeeded needs, bool forChange) => needs switch
    {
        AccessNeeded.Known => null,
        // The root is known to everybody, so not being allowed to read it tells nothing either
        AccessNeeded.Readable => tree.GetAccess(User, PhysicalPath).CanRead ? null
            : VirtualPath == "" ? NotFound() : StatusCode(StatusCodes.Status403Forbidden),
        // For everyone else there is no such thing, which is answered like a missing one
        AccessNeeded.SeesConfiguration => tree.GetConfigAccess(User, PhysicalPath) >= ConfigAccess.Read ? null : Missing(forChange),
        AccessNeeded.ChangesConfiguration => tree.GetConfigAccess(User, PhysicalPath) switch
        {
            ConfigAccess.ReadAndWrite => null,
            ConfigAccess.Read => StatusCode(StatusCodes.Status403Forbidden, configTexts.ReadOnly),
            _ => Missing(forChange)
        },
        AccessNeeded.SeesKeywords => tree.GetKeywordsAccess(User, PhysicalPath) >= KeywordsAccess.Read ? null : Missing(forChange),
        AccessNeeded.ChangesKeywords => tree.GetKeywordsAccess(User, PhysicalPath) switch
        {
            KeywordsAccess.ReadAndWrite => null,
            KeywordsAccess.Read => StatusCode(StatusCodes.Status403Forbidden, keywordsTexts.CantChange),
            _ => Missing(forChange)
        },
        AccessNeeded.ManagesPermissions => tree.CanManageConfiguration(User) ? null : Missing(forChange),
        _ => throw new InvalidOperationException($"Unknown access {needs}.")
    };

    private IActionResult Missing(bool forChange)
        => forChange ? NotFound(texts.PathNotFound) : NotFound();

    /// <summary>Whether the user may know of the entry if no password locked anything.</summary>
    private bool IsKnownBehindPasswords(string physicalPath)
    {
        using IDisposable ignoring = passwordLocks.IgnoringLocks();
        return tree.IsKnown(User, physicalPath);
    }

    /// <summary>The protection that locks the entry (one the user may know of) for this request, or null.</summary>
    private Protection? LockOf(string physicalPath)
        => IsKnownBehindPasswords(physicalPath) ? passwordLocks.FirstLocked(physicalPath) : null;

    /// <summary>
    /// For an address where nothing is: the protection that locks the nearest directory above it that exists (and that the user may know of),
    /// with that directory. Whether something is inside a locked directory is part of what its password protects, so a missing path in it is
    /// asked the password of, as one that is there would be. (Null, null) where nothing above is locked.
    /// </summary>
    private (Protection?, string?) LockAboveMissing()
    {
        string[] names = VirtualPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int count = names.Length - 1; count >= 0; count--)
        {
            if (path.ToPhysicalPath(string.Join('/', names.Take(count))) is not { } above)
                continue;
            return System.IO.Directory.Exists(above) && LockOf(above) is { } locked ? (locked, above) : (null, null);
        }

        return (null, null);
    }

    /// <summary>The page that asks for the password of the entry that has it (the one asked for, or a directory above it).</summary>
    private PageResult AskForPassword(Protection locked, string requestedPhysicalPath)
    {
        Response.StatusCode = passwordGate.MarkRequired(HttpContext, locked, requestedPhysicalPath);
        string display = passwordGate.Display(locked, requestedPhysicalPath);
        PasswordPrompt = new _PasswordPrompt
        {
            Address = passwordGate.AddressOf(locked, requestedPhysicalPath),
            Display = display,
            IsFile = path.ToPhysicalPath(display) is { } shown && System.IO.File.Exists(shown)
        };
        return Page();
    }

    private string VirtualPathOfRequest()
        => Request.Path.Value!.TrimStart('/').TrimEnd('/');

    /// <summary>
    /// Whether the address has a backslash, which no name has: nothing is there. (Paths within the app may be written with one, so without
    /// this it would lead to an entry, past what looks at the names between the slashes of the address.)
    /// </summary>
    private bool HasBackslash => VirtualPath.Contains('\\');

    /// <summary>
    /// Whether a parameter of the query is there more than once (<c>?rename=a&amp;rename=b</c>). Nothing the pages ask for does that, and it
    /// would be read as the values joined by a comma ("a,b"), which is a valid name: such a request is refused instead of guessed at.
    /// </summary>
    private bool HasRepeatedParameter => Request.Query.Any(parameter => parameter.Value.Count > 1);

    /// <summary>
    /// Whether the query asks to see what isn't listed, which is for admins only. Refused whatever the path, so the answer tells nothing
    /// about it.
    /// </summary>
    private bool AsksForUnlistedWithoutRight
        => Request.Query.ContainsKey(DirectoryView.ShowUnlistedParameter) && !tree.CanManageConfiguration(User);

    /// <summary>Whether a page is asked for: what no action answers, also of an earlier state, but for what the history answers a script with.</summary>
    private bool AsksForPage => actions.Choose<IEntryGetAction>(Request.Query).Action is null && !Request.Query.ContainsKey(ArchiveGate.UnzipParameter)
        && (!HistoryRequests.IsFor(Request.Query) || HistoryRequests.ShowsPage(Request.Query));
}
