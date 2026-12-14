using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Listing;
using Notes.Features.Live;
using Notes.Features.Markdown.Titles;
using Notes.Features.Passwords;
using Notes.Features.Preferences.Options;
using Notes.Pages.Browse;

namespace Notes.Features.RecentlyOpened;

/// <summary>An entry that was recently opened, as the listing of a directory above it shows it.</summary>
/// <param name="Address">Where its link leads (its editor where <c>openMarkdownIn</c> says so).</param>
/// <param name="Path">Its path from the directory of the listing (<c>usage/browsing.md</c>).</param>
/// <param name="Folder">The directory it is in, from that of the listing (<c>usage</c>).</param>
/// <param name="ShownName">Its title, or its name where it has none.</param>
/// <param name="Icon">Its icon (Font Awesome classes).</param>
/// <param name="HasEditor">Whether it is a Markdown file, which Alt and a click on it opens in its other view.</param>
public sealed record RecentEntry(string Address, string Path, string Folder, string Name, string ShownName, string Icon, bool HasEditor,
    bool OpensInEditor);

/// <summary>
/// Tells the page of each directory what its user recently opened further down in it (the message <see cref="MessageName"/>: a list of <see
/// cref="RecentEntry"/>, the latest first), for the last part of the listing (_RecentlyOpened.ts). Every other page gets an empty list. Which
/// entries those are is specified in docs/preferences/listing.md, Recently opened.
/// </summary>
public sealed class RecentlyOpenedLiveUpdates(TabSessions sessions, IPathService paths, AccessTree tree, FolderConfigStore configs,
    ListingArranger arranger, LiveConnections connections, PasswordLocks locks, TimeProvider time, ILogger<RecentlyOpenedLiveUpdates> logger)
    : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "recentlyOpened";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => sessions.Changed += wake, () => sessions.Changed -= wake);

    protected override object DataFor(LiveConnection connection)
    {
        if (connection is not { UserId: { } userId, EntryPath: { } entry })
            return Array.Empty<RecentEntry>();
        // (Most pages have nothing to be told: they don't look at the disk)
        IReadOnlyList<string> recent = sessions.RecentEntriesOf(userId);
        if (recent.Count == 0 || paths.ToPhysicalPath(entry) is not { } directory || !Directory.Exists(directory)
            || !tree.CanOpen(connection.User, directory))
            return Array.Empty<RecentEntry>();

        // Every entry asks about the same folders: their configuration is read once
        using IDisposable scope = ConfigReadScope.Begin();
        // (The root's virtual path is ".")
        string prefix = paths.ToVirtualPath(directory) is var virtualPath and not "." ? virtualPath + "/" : "";
        return recent
            .Where(path => IsFurtherDown(path, prefix))
            .Select(path => EntryAt(connection.User, path, prefix))
            .OfType<RecentEntry>()
            // The page shows as many of them as its options say, which its address may set
            .Take(OptionSettings.MaxRecentlyOpened)
            .ToList();
    }

    /// <summary>Whether the path is in the directory of the prefix, but not directly: what is directly in it is in the listing already.</summary>
    private static bool IsFurtherDown(string path, string prefix)
        => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && path.IndexOf('/', prefix.Length) >= 0;

    /// <summary>The entry at the path, or null if it is gone, has a password (or is in a directory with one), or the user can't find it.</summary>
    private RecentEntry? EntryAt(ClaimsPrincipal user, string path, string prefix)
    {
        if (paths.ToPhysicalPath(path) is not { } physicalPath)
            return null;
        bool isDirectory = Directory.Exists(physicalPath);
        // Also while it is unlocked: the listing of a directory without a password tells of nothing behind one
        if (Locks.ProtectionsOf(physicalPath, configs.Get, isDirectory).Count > 0)
            return null;
        // (As the entries are named, however the address was typed)
        string virtualPath = paths.ToVirtualPath(physicalPath);
        if (!tree.CanFind(user, virtualPath, prefix))
            return null;

        int nameAt = virtualPath.LastIndexOf('/') + 1;
        string name = virtualPath[nameAt..];
        bool opensInEditor = !isDirectory && arranger.OpensInEditor(user, physicalPath);
        return new RecentEntry(
            Address: VirtualPaths.ToAddress(virtualPath) + (opensInEditor ? "?edit" : ""),
            Path: virtualPath[prefix.Length..],
            Folder: virtualPath[prefix.Length..(nameAt - 1)],
            Name: name,
            ShownName: arranger.LookOf(user, physicalPath, isDirectory, canRead: true).Title ?? name,
            Icon: isDirectory ? EntryIcons.Directory : EntryIcons.OfFile(name),
            HasEditor: !isDirectory && MarkdownTitles.IsMarkdown(physicalPath),
            OpensInEditor: opensInEditor);
    }
}
