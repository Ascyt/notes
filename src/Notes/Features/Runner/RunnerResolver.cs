using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Listing;
using Notes.Features.Markdown.Titles;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Features.Redirects;
using Notes.Features.ZippedFolders;
using Notes.Pages.Browse;

namespace Notes.Features.Runner;

/// <summary>Where a runner query leads.</summary>
/// <param name="VirtualPath">The virtual path of the entry it goes to, or null if there is none.</param>
/// <param name="Matches">What the last part of the query matches, best first (the first is where it goes), or with a trailing <c>/</c> what is in the directory; empty where it ends with <c>..</c> or <c>.</c>, or lists an empty directory.</param>
/// <param name="Redirect">The redirect whose short name the last part is, which it goes to before anything it matches; null if it is none.</param>
public sealed record RunnerResult(string? VirtualPath, IReadOnlyList<RunnerCandidate> Matches, RedirectLink? Redirect = null)
{
    public static readonly RunnerResult Nowhere = new(null, []);
}

/// <summary>
/// Follows a runner query from a directory, as a shell follows a path: parts separated by <c>/</c>, each matched among the entries of the
/// directory reached so far (<see cref="RunnerMatching"/>), the best match taken; <c>..</c> goes up (not above the root), <c>.</c> stays, and a
/// leading <c>/</c> starts at the root. A trailing <c>/</c> lists what is in the directory reached (all of it matches, in the listing's order),
/// except after nothing but slashes, which is the root itself. Only what the listing would show the user counts, and only what they may open; the last part may also
/// be an entry a password locks (going there asks for it). Nothing below an archived folder that is zipped is matched: what is in it isn't on
/// disk until it is unzipped. A part that is the whole short name of a redirect in its directory means the redirect before any entry
/// (docs/preferences/redirects.md, In the runner).
/// </summary>
public sealed class RunnerResolver(EntryLocations locations, IPathService path, AccessTree tree, PasswordLocks passwords,
    ArchivedFolders archives, ListingArranger arranger, ShownTitles titles, RedirectListing redirects)
{
    /// <summary>Hidden and system entries are entries like any other (as in the listing).</summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <param name="startVirtualPath">The directory the query starts from, unless it starts with <c>/</c> (<c>""</c> for the root).</param>
    public async Task<RunnerResult> ResolveAsync(ClaimsPrincipal user, string startVirtualPath, string query)
    {
        string[] parts = query.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string current = query.StartsWith('/') ? "" : startVirtualPath;
        // "docs/": every part is a directory to go into, and what is in the last one is listed
        bool listsContents = query.EndsWith('/');
        // Nothing but slashes: the root (or the directory itself)
        if (parts.Length == 0)
            return query.StartsWith('/') ? new RunnerResult("", []) : RunnerResult.Nowhere;

        for (int i = 0; i < parts.Length; i++)
        {
            bool isLast = i == parts.Length - 1 && !listsContents;
            string part = parts[i];

            // Up or here: no entry is matched, the directory reached so far is where it goes
            if (part is "." or "..")
            {
                if (part == "..")
                    current = ParentOf(current);
                if (isLast)
                    return new RunnerResult(current, []);
                continue;
            }

            if (await CandidatesInAsync(user, current, isLast) is not { } candidates)
                return RunnerResult.Nowhere;
            // A whole short name comes before every entry. Before the last part it leads on only to a directory that can be gone into.
            RedirectLink? redirect = redirects.Find(user, path.ToPhysicalPath(current)!, current, part);
            if (!isLast && redirect?.VirtualPath is { } target && CanGoInto(user, target))
            {
                current = target;
                continue;
            }

            // Before the last part, only a directory the runner can go into leads on
            List<RunnerCandidate> matches = RunnerMatching.Match(part, isLast ? candidates : [.. candidates.Where(candidate => candidate.CanGoInto)]);
            if (isLast && redirect is not null)
                return new RunnerResult(null, matches, redirect);
            if (matches.Count == 0)
                return RunnerResult.Nowhere;
            if (isLast)
                return new RunnerResult(matches[0].VirtualPath, matches);
            current = matches[0].VirtualPath;
        }

        if (!listsContents || await CandidatesInAsync(user, current, withPasswordLocked: true) is not { } contents)
            return RunnerResult.Nowhere;
        // An empty directory: it is where it goes, as for ".."
        return contents.Count == 0 ? new RunnerResult(current, []) : new RunnerResult(contents[0].VirtualPath, contents);
    }

    /// <summary>Whether the path is a directory the user may open, with what is in it on disk (not zipped).</summary>
    public bool CanGoInto(ClaimsPrincipal user, string virtualPath)
        => path.ToPhysicalPath(virtualPath) is { } physicalPath && Directory.Exists(physicalPath) && tree.CanOpen(user, physicalPath)
           && archives.ArchiveStateOf(physicalPath) is null or ArchiveState.Unzipped;

    /// <summary>What is in the directory that the user may open, as the listing shows it and in its order; nothing if they can't go into it.</summary>
    public async Task<IReadOnlyList<RunnerCandidate>> OpenableInAsync(ClaimsPrincipal user, string virtualDirectory)
        => CanGoInto(user, virtualDirectory) ? await CandidatesInAsync(user, virtualDirectory, withPasswordLocked: false) ?? [] : [];

    /// <summary>
    /// The entries of the directory the user may go to, as the listing shows them (directories, lists, files, media, each in the order of the listing,
    /// the pinned first, see <see cref="ListingArranger"/>), by their titles, or null if they may not see what is in it. An entry a password locks only where <paramref name="withPasswordLocked"/>.
    /// </summary>
    private async Task<List<RunnerCandidate>?> CandidatesInAsync(ClaimsPrincipal user, string virtualDirectory, bool withPasswordLocked)
    {
        if (path.ToPhysicalPath(virtualDirectory) is not { } physicalDirectory || !Directory.Exists(physicalDirectory)
            || !tree.GetAccess(user, physicalDirectory, isDirectory: true).CanRead)
            return null;

        List<(RunnerCandidate Candidate, ListedLook Look, FileSystemInfo Info)> found = [];
        // As the listing has them: with the bridges mounted here, without what the site doesn't show, the app's data or the settings
        IEnumerable<ChildEntry> children = locations.ListDirectory(new DirectoryInfo(physicalDirectory), ListOptions)
            .Where(child => tree.IsExposed(child.Entry.FullName));
        foreach (ChildEntry child in children)
        {
            bool isDirectory = child.Entry is DirectoryInfo;
            if (isDirectory ? child.Name == PathService.ReservedName : OwnFile.IsOwnFile(child.Name))
                continue;

            string physicalPath = child.Entry.FullName;
            EntryAccessInfo access = tree.GetAccess(user, physicalPath, isDirectory);
            // What the permissions don't list for the user isn't in their listing either
            if (!access.Listed)
                continue;
            bool canOpen = access.CanRead;
            if (!canOpen && !(withPasswordLocked && IsLockedByPassword(user, physicalPath, isDirectory)))
                continue;

            // An archived folder that isn't unzipped has nothing in it on disk to match
            bool canGoInto = isDirectory && canOpen && archives.ArchiveStateOf(physicalPath) is null or ArchiveState.Unzipped;
            ListedLook look = arranger.LookOf(user, physicalPath, isDirectory, canOpen);
            RunnerCandidate candidate = new(child.Name, look.Title,
                isDirectory ? look.IsList ? RunnerEntryGroup.List : RunnerEntryGroup.Directory : MediaEntries.IsMedia(child.Name) ? RunnerEntryGroup.Media : RunnerEntryGroup.File,
                ChildPath(virtualDirectory, child.Name), canGoInto, PasswordLocked: !canOpen);
            found.Add((candidate, look, child.Entry));
        }

        IReadOnlyList<(RunnerCandidate Candidate, ListedLook Look, FileSystemInfo Info)> shown = await titles.InAsync(found, user,
            entry => entry.Info.FullName, entry => entry.Candidate.Title,
            (entry, title) => entry with { Candidate = entry.Candidate with { Title = title } });

        // Each kind in the order of the listing, the pinned first
        ListingOrder order = arranger.OrderOf(user, physicalDirectory);
        return [.. Enum.GetValues<RunnerEntryGroup>().SelectMany(group => ListingArranger.PinnedFirst(
            shown.Where(entry => entry.Candidate.Group == group), entry => entry.Look.Pinned,
            entry => arranger.WithValue(new OrderedEntry(entry.Candidate.Name, entry.Candidate.ShownName, entry.Candidate.IsDirectory,
                !entry.Candidate.PasswordLocked, entry.Info), entry.Info.FullName, order),
            order).Select(entry => entry.Candidate))];
    }

    /// <summary>Whether the user could read the entry but for a password (as the listing tells a lock of a password from one of the permissions).</summary>
    private bool IsLockedByPassword(ClaimsPrincipal user, string physicalPath, bool isDirectory)
    {
        using IDisposable ignoring = passwords.IgnoringLocks();
        return tree.GetAccess(user, physicalPath, isDirectory).CanRead;
    }

    private static string ChildPath(string virtualDirectory, string name)
        => virtualDirectory == "" ? name : virtualDirectory + "/" + name;

    private static string ParentOf(string virtualPath)
        => virtualPath.LastIndexOf('/') is var slash and >= 0 ? virtualPath[..slash] : "";
}
