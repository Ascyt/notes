using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.Assets;
using Notes.Features.Components.Breadcrumb;
using Notes.Features.Components.Selection;
using Notes.Features.Components.Toolbar;
using Notes.Features.Configuration;
using Notes.Features.EntrySettings;
using Notes.Features.Helpers;
using Notes.Features.HistoryViewing.Commits;
using Notes.Features.HistoryViewing.Requests;
using Notes.Features.HistoryViewing.States;
using Notes.Features.HistoryViewing.Views;
using Notes.Features.Listing;
using Notes.Features.Lists;
using Notes.Features.Lists.Table;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.OwnFiles;
using Notes.Pages.Browse.EntryTable;

namespace Notes.Pages.Browse;

/// <summary>
/// The listing of a directory (<c>DirectoryView.cshtml</c>), with its parts: the pinned entries, the groups of directories, lists, items and files
/// (<see cref="EntryTable._EntryGroup"/>), the grid of the media (<see cref="MediaGrid._MediaGroup"/>). Each kind is numbered through: its
/// pinned entries first, then the others.
/// </summary>
public class DirectoryView(EntryLocations locations, IPathService path, AccessTree tree) : PageModel
{
    /// <summary>The styles that all parts of the listing share, by their path in the library (see <see cref="ComponentAssets"/>).</summary>
    public const string Styles = "Pages/Browse/DirectoryView.css";

    public string VirtualPath { get; init; } = "";
    public string PhysicalPath { get; init; } = "";

    /// <summary>The user looking at the directory.</summary>
    public ClaimsPrincipal Viewer { get; init; } = new();

    /// <summary>
    /// The subdirectories: for a logged-in user all of them (who may read a directory sees the names of everything in it), for an anonymous
    /// user only those they may open. Without the lists.
    /// </summary>
    public ListedEntry[] Directories { get; private set; } = [];

    /// <summary>The subdirectories that are lists, as far as the user may be told, which are listed after the others.</summary>
    public ListedEntry[] Lists { get; private set; } = [];

    /// <summary>
    /// In a list, its items: the Markdown files, which are in a table of their own before the other files. The pinned are the first of them.
    /// </summary>
    public ListedEntry[] Items { get; private set; } = [];

    /// <summary>The files, chosen like <see cref="Directories"/>, but without the media and the <see cref="Items"/>.</summary>
    public ListedEntry[] Files { get; private set; } = [];

    /// <summary>The images and videos (<see cref="MediaEntries"/>), chosen like the files, which are shown in a grid of their own.</summary>
    public ListedEntry[] Media { get; private set; } = [];

    /// <summary>The pinned directories, which are listed under Pinned instead of with the others (none in an earlier state).</summary>
    public ListedEntry[] PinnedDirectories { get; private set; } = [];

    /// <summary>The pinned files, as <see cref="PinnedDirectories"/>, without the <see cref="Items"/>.</summary>
    public ListedEntry[] PinnedFiles { get; private set; } = [];

    /// <summary>The pinned media, as <see cref="PinnedDirectories"/>, listed as rows.</summary>
    public ListedEntry[] PinnedMedia { get; private set; } = [];

    public bool HasPinned => PinnedDirectories.Length + PinnedFiles.Length + PinnedMedia.Length + PinnedRedirects.Count > 0;

    /// <summary>The entries of the kind that aren't listed under Pinned but in their own part of the listing.</summary>
    public ListedEntry[] UnpinnedOf(EntryType type) => type switch
    {
        EntryType.Directory => [.. Directories, .. Lists],
        EntryType.File => [.. Items, .. Files],
        _ => Media
    };

    public ListedEntry[] PinnedOf(EntryType type) => type switch
    {
        EntryType.Directory => PinnedDirectories,
        EntryType.File => PinnedFiles,
        _ => PinnedMedia
    };

    /// <summary>How many of the kind there are, pinned or not, which is what their numbers count to.</summary>
    public int CountOf(EntryType type) => PinnedOf(type).Length + UnpinnedOf(type).Length;

    /// <summary>Whether the user may see what is in the directory; without it the listing stays empty.</summary>
    public bool CanBrowse { get; init; }

    /// <summary>What tells entries that a password locks from those the user may not read, for the directory as it is now.</summary>
    public Features.Passwords.PasswordLocks? Passwords { get; init; }

    /// <summary>What tells archived folders, for the directory as it is now (none for an earlier state).</summary>
    public Features.ZippedFolders.ArchivedFolders? Archives { get; init; }

    /// <summary>What is wrong with the directory itself, if it is an archived folder that needs attention (as it is now only).</summary>
    public Features.ZippedFolders.Problems._FolderProblems? Problems { get; init; }

    /// <summary>Tells which of the directories in it need attention.</summary>
    public Features.ZippedFolders.Problems.ProblemsForUsers? ProblemMarks { get; init; }

    /// <summary>What unzips uploaded archives, and the configurations that say which are to be: for the directory as it is now.</summary>
    public Features.Components.Upload.UploadedArchiveUnzipper? Unzipper { get; init; }

    public Features.Configuration.FolderConfigStore? Configs { get; init; }

    /// <summary>What the user may do with the definition that makes it a list (or would): nothing in an earlier state.</summary>
    public Features.Auth.ConfigAccess ListDefinitionAccess { get; init; } = Features.Auth.ConfigAccess.None;

    /// <summary>What the directory says about being a list. An earlier state is shown as an ordinary directory.</summary>
    public ListDefinitionState ListDefinition { get; init; } = ListDefinitionState.Missing;

    public bool IsList => ListDefinition.Definition is not null;

    /// <summary>In a list, the values of its items: made once it is known which there are (<see cref="Init"/>).</summary>
    public ItemTable? ItemTable { get; set; }

    /// <summary>In a list, what the heads of its columns lead to.</summary>
    public ListingOrderLinks? OrderLinks { get; set; }

    /// <summary>The titles, pins and order of the entries, for the directory as it is now.</summary>
    public ListingArranger? Arranger { get; init; }

    /// <summary>Which entries have a card, for the directory as it is now.</summary>
    public Features.Markdown.Cards.EntryCards? Cards { get; init; }

    /// <summary>What the references in the titles show, for the directory as it is now.</summary>
    public ShownTitles? Titles { get; init; }

    /// <summary>
    /// The order of the listing. For an earlier state it is the directory's as it is now, by what the history knows of its entries: their
    /// names, and their types.
    /// </summary>
    public ListingOrder Order { get; private set; } = ListingOrder.Default;

    /// <summary>How an entry of the directory as it is now is shown, by what the user may do with it.</summary>
    private ListedKind KindOf(string physicalPath, bool isDirectory)
    {
        if (tree.GetAccess(Viewer, physicalPath, isDirectory).CanRead)
            return ListedKind.Open;
        if (Passwords is null)
            return ListedKind.Locked;

        // Only what could be read without the passwords is said to be locked by one: the rest is no business of the user
        using IDisposable ignoring = Passwords.IgnoringLocks();
        return tree.GetAccess(Viewer, physicalPath, isDirectory).CanRead ? ListedKind.PasswordLocked : ListedKind.Locked;
    }

    /// <summary>Whether its address has something created in it (<c>?new-directory</c>, <c>?new-file</c>), which the page's script does.</summary>
    public bool CreatesByAddress { get; init; }

    /// <summary>Which earlier state is shown (<c>?before=</c> or <c>?commit=</c>), or null for the directory as it is.</summary>
    public EarlierStateParameter? Shown { get; init; }

    public bool ShowsEarlierState => Shown is not null;

    /// <summary>Whether it shows the changes of the commit (<c>&amp;changes</c>): only what it changed, marked, and nothing else.</summary>
    public bool ShowsChanges { get; init; }

    /// <summary>
    /// In the view of a commit, the way between its state and its changes (<see cref="ToolbarButtons.CommitChanges"/>); otherwise null.
    /// </summary>
    public ToolbarButton? CommitChangesButton { get; init; }

    /// <summary>
    /// Whether the page offers selecting entries. It needs the user's own id (the selection is kept under it), so not for someone who is not
    /// logged in, and it is for changing things, so not in an earlier state.
    /// </summary>
    public bool CanSelect => Viewer.Identity?.IsAuthenticated == true && !ShowsEarlierState;

    /// <summary>Whether there is <b>Create other...</b> below the listing, for whoever could at least make a redirect for themselves.</summary>
    public bool OffersCreatingOther => CanSelect && CanBrowse;

    /// <summary>
    /// Whether downloading the directory (and the selection) asks how to make the archive first (_ArchiveModal). The archive is made for the
    /// user's own id, as the selection is kept, so it is where selecting is; elsewhere the directory is downloaded as a zip at once.
    /// </summary>
    public bool OffersArchiveOptions => CanSelect;

    /// <summary>Whether the directory has a password of its own that is unlocked now: the toolbar has the button that locks it again.</summary>
    public bool OwnPasswordUnlocked { get; init; }

    /// <summary>Whether the directory is an archived folder that is unzipped now: the toolbar has the button that zips it.</summary>
    public bool IsUnzippedArchive { get; init; }

    /// <summary>Whether it is archived encrypted (the zip button is the shield then).</summary>
    public bool IsEncryptedArchive { get; init; }

    /// <summary>
    /// Whether files in the listing lie on the disk unencrypted while the directories in it are encrypted: told to who can change something here.
    /// </summary>
    public bool HasUnencryptedFiles { get; private set; }

    /// <summary>Whether the user is an admin: the page has the way to the permissions of the directory, and to what isn't listed.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>What the user may do with the configuration of the directory; the page has the way to it if they may open it.</summary>
    public ConfigAccess ConfigAccess { get; init; }

    /// <summary>What the user may do with the keywords of the directory: nothing in an earlier state.</summary>
    public KeywordsAccess KeywordsAccess { get; init; } = KeywordsAccess.None;

    /// <summary>Which of its settings have anything set, for the color of the buttons that lead there.</summary>
    public SettingsInUse SettingsInUse { get; init; } = SettingsInUse.None;

    /// <summary>
    /// The parameter with which an admin asks to see also the entries that aren't listed for them, marked (everyone else is refused it).
    /// </summary>
    public const string ShowUnlistedParameter = "showUnlisted";

    /// <summary>Whether the listing shows the entries that aren't listed for the user too (<see cref="ShowUnlistedParameter"/>).</summary>
    public bool ShowsUnlisted { get; init; }

    /// <summary>
    /// Whether the directory has entries the user knows of that aren't listed for them, shown or not. For an admin the toolbar then has the
    /// button that shows them (or hides them again).
    /// </summary>
    public bool HasUnlisted { get; private set; }

    /// <summary>Whether the page has the way to the earlier states of the directory.</summary>
    public HistoryButtonState HistoryButton { get; init; } = HistoryButtonState.Hidden;

    /// <summary>
    /// In the view of a commit, the sidebar of the list of changes with what it shows from the start; otherwise null (it starts empty).
    /// </summary>
    public _CommitSidebar? CommitSidebar { get; init; }

    /// <summary>In an earlier state: the directories above that can't be seen as they were, for the breadcrumb.</summary>
    public IReadOnlyDictionary<string, ParentWithoutHistory> ParentsWithoutHistory { get; init; } = new Dictionary<string, ParentWithoutHistory>();

    /// <summary>Why the user can't delete the directory, or null if they can.</summary>
    public string? DeleteDeniedReason { get; private set; }

    /// <summary>Why the user can't rename the directory, or null if they can.</summary>
    public string? RenameDeniedReason { get; private set; }

    /// <summary>Why the user can't add entries (create, upload, copy or move here), or null if they can.</summary>
    public string? CreateDeniedReason { get; private set; }

    /// <summary>
    /// Whether the user can't change anything here: neither add entries nor delete the directory. The page then doesn't offer the buttons
    /// that change things (create, upload) at all, instead of showing them disabled.
    /// </summary>
    public bool IsReadOnly => ShowsEarlierState || (CreateDeniedReason is not null && DeleteDeniedReason is not null);

    /// <summary>
    /// Whether the group of directories is there: it has some, or its button to add one. An empty group with nothing to add is left out.
    /// </summary>
    public bool ShowsDirectories => Directories.Length > 0 || !IsReadOnly;

    /// <summary>Whether the table of the items is there (as <see cref="ShowsDirectories"/>), which has the button to add a file in a list.</summary>
    public bool ShowsItems => IsList && (Items.Length > 0 || !IsReadOnly);

    /// <summary>Whether the group of files is there (as <see cref="ShowsDirectories"/>).</summary>
    public bool ShowsFiles => Files.Length > 0 || (!IsReadOnly && !IsList);

    /// <summary>Whether there is nothing to show at all.</summary>
    public bool IsEmpty => !HasPinned && Groups.Count == 0 && Media.Length == 0 && UnpinnedRedirects.Count == 0;

    /// <summary>The groups that are there, in order, but for the pinned entries before them, and the media and redirects after them.</summary>
    public IReadOnlyList<EntryGroupKind> Groups =>
    [
        .. ShowsDirectories ? [EntryGroupKind.Directories] : Array.Empty<EntryGroupKind>(),
        .. Lists.Length > 0 ? [EntryGroupKind.Lists] : Array.Empty<EntryGroupKind>(),
        .. ShowsItems ? [EntryGroupKind.Items] : Array.Empty<EntryGroupKind>(),
        .. ShowsFiles ? [EntryGroupKind.Files] : Array.Empty<EntryGroupKind>()
    ];

    /// <summary>The listed redirects of the directory (none in an earlier state).</summary>
    public IReadOnlyList<Features.Redirects.RedirectLink> Redirects { get; init; } = [];

    /// <summary>Whether the redirect leads to an entry with a card, which it shows then.</summary>
    public bool HasCard(Features.Redirects.RedirectLink redirect)
        => redirect.VirtualPath is { } target && Cards?.HasCardAt(Viewer, target) == true;

    /// <summary>The pinned ones, after the pinned entries.</summary>
    public IReadOnlyList<Features.Redirects.RedirectLink> PinnedRedirects => [.. Redirects.Where(redirect => redirect.IsPinned)];

    /// <summary>The others, after everything else.</summary>
    public IReadOnlyList<Features.Redirects.RedirectLink> UnpinnedRedirects => [.. Redirects.Where(redirect => !redirect.IsPinned)];

    /// <summary>What the user has selected (anywhere) when the page is made.</summary>
    public SelectionSnapshot Selection { get; init; } = SelectionSnapshot.Empty;

    /// <summary>What the selected entries are like for this browser now, for the card.</summary>
    public SelectionStatus SelectionStatus { get; init; } = SelectionStatus.None;

    public bool IsRoot => VirtualPath == "";

    /// <summary>
    /// The path of the directory as the listing names it, which (other than <see cref="VirtualPath"/>) is the same however the address was
    /// typed.
    /// </summary>
    public string CanonicalVirtualPath
        => ToVirtualPath(PhysicalPath) is var virtualPath and not "." ? virtualPath : "";

    private HashSet<string>? _selectedPaths;

    /// <summary>How many entries "Recently opened" has at most, at the end of the listing; 0 where the listing has no such part.</summary>
    public int MaxRecentlyOpened { get; init; }

    /// <summary>Whether "Recently opened" may have entries, so that the page says that they are loading.</summary>
    public bool MayHaveRecentlyOpened { get; init; }

    /// <summary>Asked for every entry of the listing, so not a search through the selection each time.</summary>
    public bool IsSelected(string virtualPath)
        => (_selectedPaths ??= new HashSet<string>(Selection.Paths, StringComparer.OrdinalIgnoreCase)).Contains(virtualPath);

    /// <summary>The same for a redirect, by the path an entry of its name would have.</summary>
    public bool IsRedirectSelected(string path)
        => Selection.Redirects.Any(redirect => string.Equals(redirect.Path, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>The file with how its unzipping goes, if it is an uploaded archive that is to be unzipped (or couldn't be).</summary>
    private ListedEntry WithUnzipping(ListedEntry file)
    {
        if (Unzipper is null || Configs?.Get(PhysicalPath).Config?.FindFile(System.IO.Path.GetFileName(file.Path)) is not { } entry)
            return file;
        if (entry.UnzipPending)
        {
            // (After a restart nothing unzips it yet: it starts now)
            // (Storage operations are switched off: it is a file for now)
            if (!Unzipper.EnsureRunning(file.Path))
                return file;
            return file with { UnzipProgress = Unzipper.StatusOf(file.Path)?.Fraction ?? 0 };
        }
        return entry.UnzipError is { } error ? file with { UnzipError = error } : file;
    }

    public async Task InitAsync()
    {
        if (!CanBrowse)
            return;

        (ChildEntry[] children, ListedEntry[] directories, ListedEntry[] files) = FindEntries();
        if (Titles is not null)
            files = [.. await Titles.InAsync(files, Viewer, file => file.Path, file => file.Title, (file, title) => file with { Title = title })];
        Init(children, directories, files);
    }

    /// <summary>What is in the directory, and the entries of it that are shown.</summary>
    private (ChildEntry[] Children, ListedEntry[] Directories, ListedEntry[] Files) FindEntries()
    {
        // Every entry asks about the same folders: read their configuration once, not once per entry
        using IDisposable scope = ConfigReadScope.Begin();

        // The listing knows which are directories, so the permissions needn't look at the disk for each entry
        Func<string, ListedEntry> ToListed(bool isDirectory) => entry =>
        {
            ListedKind kind = KindOf(entry, isDirectory);
            // (One a password locks shows its zipper too, after the lock)
            Features.ZippedFolders.ArchiveState? archived = kind is ListedKind.Open or ListedKind.PasswordLocked && isDirectory
                ? Archives?.ArchiveStateOf(entry)
                : null;
            // The lock only says whether its own password is unlocked; whether it is encrypted is the archive's mark (a folder can be
            // encrypted with the password of an onLowestLevel folder above, and locked for one browser while it is unzipped for another)
            // A title only for what may be read; a pin for anything listed
            ListedLook look = Arranger?.LookOf(Viewer, entry, isDirectory, canRead: kind == ListedKind.Open) ?? new ListedLook(null, false);
            ListedEntry listed = new(entry, kind)
            {
                Title = look.Title,
                IsPinned = look.Pinned,
                IsList = look.IsList,
                OpensInEditor = !isDirectory && kind == ListedKind.Open && Arranger?.OpensInEditor(Viewer, entry) == true,
                HasCard = kind == ListedKind.Open && Cards?.HasCard(Viewer, entry, isDirectory) == true,
                IsUnlocked = kind == ListedKind.Open && Passwords?.HasOwnPassword(entry, isDirectory) == true,
                Archived = archived,
                // (Also of one that isn't archived, and holds an archive)
                Problem = kind is ListedKind.Open or ListedKind.PasswordLocked && isDirectory ? ProblemMarks?.MarkOf(Viewer, entry) : null,
                ArchiveEncrypted = archived is not null && Archives?.IsEncrypted(entry) == true,
                ZipProgress = archived == Features.ZippedFolders.ArchiveState.Zipping ? Archives?.ZipStatusOf(entry)?.Fraction ?? 0 : 0,
                IsUnlisted = !tree.GetAccess(Viewer, entry, isDirectory).Listed
            };
            return !isDirectory && kind == ListedKind.Open ? WithUnzipping(listed) : listed;
        };
        // Anonymous users don't see the names of what they may not read at all (see AccessTree.SeesUnreadableNames), but are asked for the
        // password of what they could read with it. What the permissions don't list for the viewer isn't shown either, whether they may open
        // it (by its address) or not, unless an admin asks for it, or the viewer selected it (they found it by its address, and see it marked
        // where it is, as long as it is selected).
        bool seesUnreadable = tree.SeesUnreadableNames(Viewer);
        bool showsUnlisted = ShowsUnlisted && IsAdmin;
        bool IsShown(ListedEntry entry) => (entry.Kind != ListedKind.Locked || seesUnreadable)
                                           && (!entry.IsUnlisted || showsUnlisted || IsSelected(path.ToVirtualPath(entry.Path)));
        // (Only what would be shown but for not being listed counts, so the button never says more than the user may know)
        bool HasHidden(ListedEntry entry) => entry.IsUnlisted && (entry.Kind != ListedKind.Locked || seesUnreadable);

        // With the bridges mounted here, which are directories like any other, and without what they hide or what the site doesn't show
        // (inside a shown directory that is only a name at the root that an address of the app takes)
        ChildEntry[] children = [.. locations.ListDirectory(new DirectoryInfo(PhysicalPath), ListOptions).Where(child
            => tree.IsExposed(child.Entry.FullName))];
        ListedEntry[] directories = [..children.Where(child => child.Entry is DirectoryInfo && child.Name != PathService.ReservedName)
            .Select(child => child.Entry.FullName)
            .Select(ToListed(isDirectory: true))];
        // The directory's own files (its settings) are no entries: they are changed through pages of their own, and never listed
        ListedEntry[] files = [..children.Where(child => child.Entry is FileInfo && !OwnFile.IsOwnFile(child.Name))
            .Select(child => child.Entry.FullName)
            .Select(ToListed(isDirectory: false))];
        HasUnlisted = directories.Any(HasHidden) || files.Any(HasHidden);
        return (children, [.. directories.Where(IsShown)], [.. files.Where(IsShown)]);
    }

    private void Init(ChildEntry[] children, ListedEntry[] directories, ListedEntry[] files)
    {
        using IDisposable scope = ConfigReadScope.Begin();

        // Ordered by what the disk knows of them, which the listing read anyway
        Dictionary<string, FileSystemInfo> infos = new(StringComparer.OrdinalIgnoreCase);
        foreach (ChildEntry child in children)
            _ = infos.TryAdd(child.Entry.FullName, child.Entry);
        Order = Arranger?.OrderOf(Viewer, PhysicalPath) ?? ListingOrder.Default;
        Arrange(directories, files, infos.GetValueOrDefault);

        if (IsRoot)
            DeleteDeniedReason = "The root directory can't be deleted.";
        else
        {
            DeleteDeniedReason = tree.DeleteDeniedReason(Viewer, PhysicalPath);
            RenameDeniedReason = tree.RenameDeniedReason(Viewer, PhysicalPath, DeleteDeniedReason);
        }

        CreateDeniedReason = tree.CreateDeniedReason(Viewer, PhysicalPath);
        // (Only by what the user sees: that there are others is not said. An archive that is still to be unzipped won't stay a file.)
        HasUnencryptedFiles = !IsReadOnly && files.Any(file => file.UnzipProgress is null)
                              && Archives?.LeavesFilesUnencrypted(PhysicalPath) == true;
    }

    /// <summary>
    /// Fills the listing with the entries of an earlier state (<see cref="Shown"/>), as <see cref="EarlierStatePermissions"/> says they are
    /// shown. Nothing in it can be changed.
    /// </summary>
    /// <param name="cantBeChanged">Why nothing of it can be changed (see <see cref="Features.HistoryViewing.HistoryTexts.CantBeChanged"/>).</param>
    /// <param name="order">The order of the directory as it is now (<see cref="Order"/>).</param>
    public void InitFromEarlierState(string cantBeChanged, IEnumerable<(ListedEntry Entry, bool IsDirectory)> entries, ListingOrder order)
    {
        (ListedEntry Entry, bool IsDirectory)[] all = [.. entries];
        Order = order;
        // (Nothing is pinned in an earlier state, and the history knows no dates or sizes: those orders go by name)
        Arrange([.. all.Where(listed => listed.IsDirectory).Select(listed => listed.Entry)],
            [.. all.Where(listed => !listed.IsDirectory).Select(listed => listed.Entry)], _ => null);
        DeleteDeniedReason = RenameDeniedReason = CreateDeniedReason = cantBeChanged;
    }

    /// <summary>
    /// Puts the entries into the parts of the listing (the pinned of each kind, the directories, the lists, …), each in <see
    /// cref="Order"/>.
    /// </summary>
    /// <param name="infoOf">What the disk knows of an entry (physical path), or null where it isn't known.</param>
    private void Arrange(ListedEntry[] directories, ListedEntry[] files, Func<string, FileSystemInfo?> infoOf)
    {
        // Only what may be read is ordered by more than its name (ListingOrder.Apply)
        OrderedEntry KeyOf(ListedEntry entry, bool isDirectory)
        {
            string name = NameOf(entry.Path);
            OrderedEntry key = new(name, entry.Title ?? name, isDirectory, entry.Kind is not (ListedKind.Locked or ListedKind.PasswordLocked),
                infoOf(entry.Path));
            return Arranger?.WithValue(key, entry.Path, Order) ?? key;
        }

        (ListedEntry[] Pinned, ListedEntry[] Others) Split(IEnumerable<ListedEntry> entries, bool isDirectory)
        {
            ListedEntry[] all = [.. entries];
            return ([.. Order.Apply(all.Where(entry => entry.IsPinned), entry => KeyOf(entry, isDirectory))],
                [.. Order.Apply(all.Where(entry => !entry.IsPinned), entry => KeyOf(entry, isDirectory))]);
        }

        (ListedEntry[] pinnedDirectories, Directories) = Split(directories.Where(directory => !directory.IsList), isDirectory: true);
        (ListedEntry[] pinnedLists, Lists) = Split(directories.Where(directory => directory.IsList), isDirectory: true);
        PinnedDirectories = [.. pinnedDirectories, .. pinnedLists];
        bool IsItem(ListedEntry file) => IsList && MarkdownTitles.IsMarkdown(file.Path);
        // (Pinned items stay in their table, where their values are seen, as its first rows)
        (ListedEntry[] pinnedItems, ListedEntry[] items) = Split(files.Where(IsItem), isDirectory: false);
        Items = [.. pinnedItems, .. items];
        (PinnedFiles, Files) = Split(files.Where(file => !IsItem(file) && !MediaEntries.IsMedia(NameOf(file.Path))), isDirectory: false);
        (PinnedMedia, Media) = Split(files.Where(file => MediaEntries.IsMedia(NameOf(file.Path))), isDirectory: false);
    }

    /// <summary>
    /// The number of an entry of a group, with as many leading zeroes as the largest number of the group has digits, so that the names
    /// start at the same place (and don't move when the group grows by a digit as entries are added).
    /// </summary>
    public static string NumberText(int index, int countInGroup)
        => (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
            .PadLeft(countInGroup.ToString(System.Globalization.CultureInfo.InvariantCulture).Length, '0');

    /// <summary>Shortcut for the entry at <paramref name="index"/>: the modifiers plus 1-9, then 0. Null after the first ten.</summary>
    public static string? NumberKey(int index, string modifiers)
        => index < 10 ? modifiers + (index + 1) % 10 : null;

    public string ToVirtualPath(string s)
        => path.ToVirtualPath(s);

    /// <summary>The virtual name of the entry (physical path), which for a bridge is not that of its physical directory.</summary>
    public string NameOf(string physicalPath)
        => locations.NameOf(physicalPath);

    /// <summary>Hidden and system entries are entries like any other.</summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
}
