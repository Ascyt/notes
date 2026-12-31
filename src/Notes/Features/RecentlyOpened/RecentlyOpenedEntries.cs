using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Listing;
using Notes.Features.Markdown.Cards;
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
/// <param name="HasCard">Whether pointing at it shows a card with what is in it.</param>
/// <param name="HasEditor">Whether it is a Markdown file, which Alt and a click on it opens in its other view.</param>
public sealed record RecentEntry(string Address, string Path, string Folder, string Name, string ShownName, string Icon, bool HasEditor,
    bool OpensInEditor, bool HasCard);

/// <summary>
/// What a user recently opened further down in a directory, for the last part of its listing (<see cref="_RecentlyOpened"/>) and for telling its
/// page when that changed (<see cref="RecentlyOpenedLiveUpdates"/>). Which entries those are is specified in docs/preferences/listing.md,
/// Recently opened.
/// </summary>
public sealed class RecentlyOpenedEntries(TabSessions sessions, IPathService paths, AccessTree tree, FolderConfigStore configs,
    ListingArranger arranger, ShownTitles titles, PasswordLocks locks, EntryCards cards)
{
    /// <summary>
    /// Whether there may be any for the directory (its virtual path): only what the user's tabs showed is looked at, not the disk, so that a
    /// page can ask while it is rendered.
    /// </summary>
    public bool MayHaveSome(string userId, string directoryPath)
        => sessions.RecentEntriesOf(userId).Any(path => IsFurtherDown(path, PrefixOf(directoryPath)));

    /// <summary>The entries, the latest first, at most as many as the option can ask for.</summary>
    /// <param name="directory">The directory on disk.</param>
    /// <param name="exceptTab">The tab that asks, if its page isn't counted yet: what it showed before isn't recent any more.</param>
    public IReadOnlyList<RecentEntry> Of(ClaimsPrincipal user, string userId, string directory, Guid? exceptTab = null)
    {
        // (Most pages have nothing to be told: they don't look at the disk)
        IReadOnlyList<string> recent = sessions.RecentEntriesOf(userId, exceptTab);
        if (recent.Count == 0 || !Directory.Exists(directory) || !tree.CanOpen(user, directory))
            return [];

        // Every entry asks about the same folders: their configuration is read once
        using IDisposable scope = ConfigReadScope.Begin();
        string prefix = PrefixOf(paths.ToVirtualPath(directory));
        return recent
            .Where(path => IsFurtherDown(path, prefix))
            .Select(path => EntryAt(user, path, prefix))
            .OfType<RecentEntry>()
            .Take(OptionSettings.MaxRecentlyOpened)
            .ToList();
    }

    /// <summary>The first of them with their names as they are shown, for the page. Asked in the request of the user.</summary>
    public async Task<IReadOnlyList<RecentEntry>> ShownAsync(ClaimsPrincipal user, string userId, string directory, Guid? exceptTab, int max)
    {
        string prefix = PrefixOf(paths.ToVirtualPath(directory));
        return await titles.InAsync([.. Of(user, userId, directory, exceptTab).Take(max)], user, entry => paths.ToPhysicalPath(prefix + entry.Path) ?? "",
            entry => entry.HasEditor ? entry.ShownName : null, (entry, title) => entry with { ShownName = title });
    }

    // (The root's virtual path is ".", or "" as an address has it)
    private static string PrefixOf(string directoryPath) => directoryPath is "" or "." ? "" : directoryPath.Trim('/') + "/";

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
        if (locks.ProtectionsOf(physicalPath, configs.Get, isDirectory).Count > 0)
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
            OpensInEditor: opensInEditor,
            HasCard: cards.HasCard(user, physicalPath, isDirectory));
    }
}
