using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.Assets;
using Notes.Features.Components.Breadcrumb;
using Notes.Features.Components.Selection;
using Notes.Features.Components.Toolbar;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.HistoryViewing.Changes;
using Notes.Features.HistoryViewing.Commits;
using Notes.Features.HistoryViewing.Requests;
using Notes.Features.HistoryViewing.States;
using Notes.Features.HistoryViewing.Views;
using Notes.Features.Listing;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.OwnFiles;

namespace Notes.Pages.Browse;

/// <summary>How an entry of the listing is shown.</summary>
public enum ListedKind
{
    /// <summary>A link to it, and it can be selected.</summary>
    Open,

    /// <summary>Only its name, with a lock: the user may not read it.</summary>
    Locked,

    /// <summary>
    /// Its name, with a lock of its own: a password locks it, which opening it asks for (it, or a directory above, that the user could
    /// otherwise read). It can't be selected.
    /// </summary>
    PasswordLocked,

    /// <summary>In an earlier state: only its name, with a crossed-out calendar, as its history can't be seen.</summary>
    NoHistory,
}

/// <summary>An entry of the listing.</summary>
/// <param name="Path">Its physical path.</param>
/// <param name="Kind">How it is shown. Only an open entry can be opened or selected.</param>
/// <param name="ExistsNow">In an earlier state: whether there is an entry at its path now, which an entry without history still links to.</param>
/// <param name="Mark">In the changes of a commit: what it did to the entry (null for a directory with changes below it, and elsewhere).</param>
public sealed record ListedEntry(string Path, ListedKind Kind, bool ExistsNow = true, ChangeMark? Mark = null)
{
    /// <summary>
    /// The name it is shown with in place of its own, or null for its own: its title, or the title of a markdown file (<see
    /// cref="MarkdownTitles"/>). Only for an entry that can be opened, as either is more than its name and kind.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>Whether it is pinned: listed under Pinned, at the top of the listing (as it is now only).</summary>
    public bool IsPinned { get; init; }

    /// <summary>
    /// Whether its link leads to its editor (<c>?edit</c>) rather than its rendered view: a Markdown file whose <c>openMarkdownIn</c> is
    /// <c>editor</c> (as it is now only).
    /// </summary>
    public bool OpensInEditor { get; init; }

    /// <summary>
    /// Whether it has a password of its own that is unlocked, which an open lock after its name shows. Only for an entry that can be opened (as
    /// it is now): one that is still locked has its lock instead.
    /// </summary>
    public bool IsUnlocked { get; init; }

    /// <summary>
    /// How it is kept if it is an archived folder (zipped or unzipped now), which a zipper after its name shows; otherwise null. Only for an
    /// entry that can be opened.
    /// </summary>
    public Features.ZippedFolders.ArchiveState? Archived { get; init; }

    /// <summary>Whether that archive is encrypted, which a shield in place of the zipper shows.</summary>
    public bool ArchiveEncrypted { get; init; }

    /// <summary>What is wrong with it if it is an archived folder that needs attention, which a triangle after its name shows; otherwise null.</summary>
    public Features.ZippedFolders.Problems._ProblemMark? Problem { get; init; }

    /// <summary>How far the step got that its zipping is at (0 to 1), while <see cref="Archived"/> is <c>Zipping</c>.</summary>
    public double ZipProgress { get; init; }

    /// <summary>
    /// An uploaded archive being unzipped, with how far the step got that it is at (0 to 1), which a bar after its name shows; otherwise null. Only for a file
    /// that can be opened.
    /// </summary>
    public double? UnzipProgress { get; init; }

    /// <summary>Why unzipping the uploaded archive failed, which a red mark after its name shows; otherwise null.</summary>
    public string? UnzipError { get; init; }

    /// <summary>
    /// Whether the permissions don't list it for the user, which a crossed-out link after its name shows. Only an admin sees such an entry in
    /// a listing, having asked for them (<see cref="DirectoryView.ShowsUnlisted"/>).
    /// </summary>
    public bool IsUnlisted { get; init; }

    public bool CanOpen => Kind == ListedKind.Open;
}

/// <summary>The kinds of entries a listing has, each a part of its own, ordered on its own, with numbers and shortcuts of its own.</summary>
public enum EntryType
{
    Directory,
    File,

    /// <summary>The images, videos and audio (<see cref="MediaEntries"/>), shown as a grid.</summary>
    Media
}

/// <summary>
/// The listing of a directory (<c>DirectoryView.cshtml</c>), with its parts: the pinned entries, the groups of directories and files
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
    /// user only those they may open.
    /// </summary>
    public ListedEntry[] Directories { get; private set; } = [];

    /// <summary>The files, chosen like <see cref="Directories"/>, but without the media.</summary>
    public ListedEntry[] Files { get; private set; } = [];

    /// <summary>The images and videos (<see cref="MediaEntries"/>), chosen like the files, which are shown in a grid of their own.</summary>
    public ListedEntry[] Media { get; private set; } = [];

    /// <summary>The pinned directories, which are listed under Pinned instead of with the others (none in an earlier state).</summary>
    public ListedEntry[] PinnedDirectories { get; private set; } = [];

    /// <summary>The pinned files, as <see cref="PinnedDirectories"/>.</summary>
    public ListedEntry[] PinnedFiles { get; private set; } = [];

    /// <summary>The pinned media, as <see cref="PinnedDirectories"/>, listed as rows.</summary>
    public ListedEntry[] PinnedMedia { get; private set; } = [];

    public bool HasPinned => PinnedDirectories.Length + PinnedFiles.Length + PinnedMedia.Length + PinnedRedirects.Count > 0;

    /// <summary>The entries of the kind that aren't pinned (in their own part of the listing).</summary>
    public ListedEntry[] UnpinnedOf(EntryType type) => type switch
    {
        EntryType.Directory => Directories,
        EntryType.File => Files,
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
    public Features.Lists.ListDefinitionState ListDefinition { get; init; } = Features.Lists.ListDefinitionState.Missing;

    /// <summary>The titles, pins and order of the entries, for the directory as it is now.</summary>
    public ListingArranger? Arranger { get; init; }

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

    /// <summary>Whether the user is an admin: the page has the way to the permissions of the directory, and to what isn't listed.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>What the user may do with the configuration of the directory; the page has the way to it if they may open it.</summary>
    public ConfigAccess ConfigAccess { get; init; }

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

    /// <summary>Whether the group of files is there (as <see cref="ShowsDirectories"/>).</summary>
    public bool ShowsFiles => Files.Length > 0 || !IsReadOnly;

    /// <summary>Whether there is nothing to show at all.</summary>
    public bool IsEmpty => !HasPinned && !ShowsDirectories && !ShowsFiles && Media.Length == 0 && UnpinnedRedirects.Count == 0;

    /// <summary>The listed redirects of the directory (none in an earlier state).</summary>
    public IReadOnlyList<Features.Redirects.RedirectLink> Redirects { get; init; } = [];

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

    /// <summary>The file with how its unzipping goes, if it is an uploaded archive that is to be unzipped (or couldn't be).</summary>
    private ListedEntry WithUnzipping(ListedEntry file)
    {
        if (Unzipper is null || Configs?.Get(PhysicalPath).Config?.FindFile(System.IO.Path.GetFileName(file.Path)) is not { } entry)
            return file;
        if (entry.UnzipPending)
        {
            // (After a restart nothing unzips it yet: it starts now)
            Unzipper.EnsureRunning(file.Path);
            return file with { UnzipProgress = Unzipper.StatusOf(file.Path)?.Fraction ?? 0 };
        }
        return entry.UnzipError is { } error ? file with { UnzipError = error } : file;
    }

    public void Init()
    {
        if (!CanBrowse)
            return;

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
                OpensInEditor = !isDirectory && kind == ListedKind.Open && Arranger?.OpensInEditor(Viewer, entry) == true,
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

        // Ordered by what the disk knows of them, which the listing read anyway
        Dictionary<string, FileSystemInfo> infos = new(StringComparer.OrdinalIgnoreCase);
        foreach (ChildEntry child in children)
            _ = infos.TryAdd(child.Entry.FullName, child.Entry);
        Order = Arranger?.OrderOf(Viewer, PhysicalPath) ?? ListingOrder.Default;
        Arrange([.. directories.Where(IsShown)], [.. files.Where(IsShown)], infos.GetValueOrDefault);

        if (IsRoot)
            DeleteDeniedReason = "The root directory can't be deleted.";
        else
        {
            DeleteDeniedReason = tree.DeleteDeniedReason(Viewer, PhysicalPath);
            RenameDeniedReason = tree.RenameDeniedReason(Viewer, PhysicalPath, DeleteDeniedReason);
        }

        CreateDeniedReason = tree.CreateDeniedReason(Viewer, PhysicalPath);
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
    /// Puts the entries into the parts of the listing (the pinned of each kind, the directories, the files, the media), each in <see
    /// cref="Order"/>.
    /// </summary>
    /// <param name="infoOf">What the disk knows of an entry (physical path), or null where it isn't known.</param>
    private void Arrange(ListedEntry[] directories, ListedEntry[] files, Func<string, FileSystemInfo?> infoOf)
    {
        // Only what may be read is ordered by more than its name (ListingOrder.Apply)
        OrderedEntry KeyOf(ListedEntry entry, bool isDirectory)
        {
            string name = NameOf(entry.Path);
            return new OrderedEntry(name, entry.Title ?? name, isDirectory, entry.Kind is not (ListedKind.Locked or ListedKind.PasswordLocked),
                infoOf(entry.Path));
        }

        (ListedEntry[] Pinned, ListedEntry[] Others) Split(IEnumerable<ListedEntry> entries, bool isDirectory)
        {
            ListedEntry[] all = [.. entries];
            return ([.. Order.Apply(all.Where(entry => entry.IsPinned), entry => KeyOf(entry, isDirectory))],
                [.. Order.Apply(all.Where(entry => !entry.IsPinned), entry => KeyOf(entry, isDirectory))]);
        }

        (PinnedDirectories, Directories) = Split(directories, isDirectory: true);
        (PinnedFiles, Files) = Split(files.Where(file => !MediaEntries.IsMedia(NameOf(file.Path))), isDirectory: false);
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
