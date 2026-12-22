using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.Passwords;
using Notes.Features.Redirects;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Markdown.References;

/// <summary>
/// Finds where the paths in a markdown file lead, for who reads it (docs/development/security-specification.md, References): a path that
/// leads nowhere and one to an entry the reader may not open are the same here.
/// </summary>
/// <remarks>Asks for the permissions of the reader and the passwords their browser has unlocked, so it is to be asked in their request.</remarks>
public sealed class ReferenceResolver(IPathService paths, EntryLocations locations, AccessTree tree, PasswordLocks locks, ArchivedFolders archives,
    RedirectFollower redirects)
{
    /// <summary>Where each of the paths leads, null for nowhere.</summary>
    public IReadOnlyDictionary<WrittenPath, ReferenceTarget?> Resolve(IReadOnlyList<WrittenPath> writtenPaths, MarkdownPage page)
    {
        List<(WrittenPath Written, string? VirtualPath, string Fragment)> wanted = [.. writtenPaths.Select(written =>
        {
            (string path, string fragment) = PathReference.SplitFragment(written.Path);
            return (written, PathReference.NamesOf(path, written.Directory) is { } names ? string.Join('/', names) : null, fragment);
        })];

        Dictionary<WrittenPath, ReferenceTarget?> targets = [];
        if (page.IsEarlierState)
        {
            // What was there then is found out by opening it
            foreach ((WrittenPath written, string? virtualPath, string fragment) in wanted)
                targets[written] = virtualPath is null ? null : LinkTo(virtualPath, fragment);
            return targets;
        }

        // (All at once: each directory is read only once, however many of the paths are in it)
        IReadOnlyList<FileSystemInfo?> found = paths.FindEntries([.. wanted.Select(path => path.VirtualPath ?? "")]);
        for (int i = 0; i < wanted.Count; i++)
        {
            (WrittenPath written, string? virtualPath, string fragment) = wanted[i];
            targets[written] = virtualPath is null ? null
                : found[i] is { } entry ? TargetOf(page.Reader, entry, virtualPath, fragment)
                : TargetOfMissing(page.Reader, virtualPath, fragment) ?? TargetOfRedirect(page.Reader, virtualPath, fragment);
        }
        return targets;
    }

    /// <summary>The virtual path of the directory the file is in ("" for the root), which the paths in it lead from.</summary>
    public string DirectoryOf(string physicalPath)
    {
        string virtualPath = locations.ToVirtualPath(physicalPath);
        int end = virtualPath.LastIndexOf('/');
        return end < 0 ? "" : virtualPath[..end];
    }

    /// <summary>What a part of a text says of the file it is from, when that isn't the page's own.</summary>
    public SourceFile SourceFileOf(string physicalPath)
        => new(DirectoryOf(physicalPath), VirtualPaths.ToAddress(locations.ToVirtualPath(physicalPath)));

    /// <summary>A link that says nothing of what is there: its address is the path as it is written.</summary>
    private static ReferenceTarget LinkTo(string virtualPath, string fragment)
        => new(VirtualPaths.ToAddress(virtualPath) + FragmentIn(virtualPath, fragment));

    /// <summary>The heading as the address of the file needs it: the ids of a markdown file have a prefix (see <see cref="MarkdownAttributes"/>).</summary>
    private static string FragmentIn(string name, string fragment)
        => fragment.Length > 1 && MarkdownTitles.IsMarkdown(name) && !fragment.StartsWith("#" + MarkdownAttributes.IdPrefix, StringComparison.Ordinal)
            ? "#" + MarkdownAttributes.IdPrefix + fragment[1..]
            : fragment;

    private ReferenceTarget? TargetOf(ClaimsPrincipal reader, FileSystemInfo entry, string virtualPath, string fragment)
    {
        if (tree.CanOpen(reader, entry))
            return new ReferenceTarget(VirtualPaths.ToAddress(paths.ToVirtualPath(entry.FullName)) + FragmentIn(entry.Name, fragment),
                entry is FileInfo && (MarkdownTitles.IsMarkdown(entry.Name) || MediaTypes.KindOf(entry.Name) != MediaKind.None) ? entry.FullName : null);
        return OnlyPasswordLocks(reader, entry.FullName) ? LinkTo(virtualPath, fragment) : null;
    }

    /// <summary>
    /// A path where nothing is, inside a directory that a password locks or that is zipped: what is in there isn't told, or not known, so it is
    /// a link in any case.
    /// </summary>
    private ReferenceTarget? TargetOfMissing(ClaimsPrincipal reader, string virtualPath, string fragment)
    {
        for (int end = virtualPath.LastIndexOf('/'); end > 0; end = virtualPath.LastIndexOf('/', end - 1))
        {
            if (paths.ToPhysicalPath(virtualPath[..end]) is not { } above)
                continue;
            bool isClosed = OnlyPasswordLocks(reader, above) || (archives.IsZipped(above) && tree.CanOpen(reader, above));
            return isClosed ? LinkTo(virtualPath, fragment) : null;
        }
        // (Nothing above it is there but the root, which a password may lock as well)
        return OnlyPasswordLocks(reader, locations.Root.PhysicalPath) ? LinkTo(virtualPath, fragment) : null;
    }

    /// <summary>What the target of the redirect on the path is, if there is one: a reference may be written with a short name, as an address may.</summary>
    private ReferenceTarget? TargetOfRedirect(ClaimsPrincipal reader, string virtualPath, string fragment)
    {
        FollowedAddress followed = redirects.Follow(reader, virtualPath);
        if (followed.OtherSite is not null)
            return LinkTo(virtualPath, fragment); // (the app sends the browser there)
        if (followed.LeadsNowhere || (followed.VirtualPath == virtualPath && followed.Query == ""))
            return null;

        ReferenceTarget? target = paths.FindEntries([followed.VirtualPath])[0] is { } entry
            ? TargetOf(reader, entry, followed.VirtualPath, "")
            : TargetOfMissing(reader, followed.VirtualPath, "");
        return target is null ? null : new ReferenceTarget(target.Address + followed.Query + FragmentIn(followed.VirtualPath, fragment),
            followed.Query == "" ? target.ShownFile : null);
    }

    /// <summary>
    /// Whether a password locks the entry or a directory above it, and the reader could open what it locks otherwise (the outermost one, which
    /// is what following the link asks the password of). Nothing is said of what is inside of that.
    /// </summary>
    private bool OnlyPasswordLocks(ClaimsPrincipal reader, string physicalPath)
    {
        if (locks.FirstLocked(physicalPath) is null)
            return false;
        string outermost = physicalPath;
        for (string? above = physicalPath; above is not null; above = locations.ParentOf(above))
            if (locks.FirstLocked(above) is not null)
                outermost = above;
        using (locks.IgnoringLocks())
            return tree.CanOpen(reader, outermost);
    }
}
