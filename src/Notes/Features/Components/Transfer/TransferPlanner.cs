using System.Security.Claims;
using Notes.Features.Addresses;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;

namespace Notes.Features.Components.Transfer;

/// <summary>
/// The first stage of a transfer: finds out what exactly is to be transferred and whether it may be. Every entry (and everything
/// inside selected directories) is checked for existence, permissions and name clashes. Touches nothing, and throws a
/// <see cref="TransferException"/> for the first problem it finds. Must run under the locks of what it checks (<see cref="EntryLocks"/>),
/// together with what is done with its result, so that nothing it didn't see can appear in the meantime.
/// </summary>
/// <remarks>The permissions each kind needs are specified in docs/development/security-specification.md.</remarks>
/// <remarks>
/// What is inside what, and which directory an entry is in, is asked of <see cref="EntryLocations"/>: across a bridge, the physical paths don't
/// say it. A copy may go from one physical directory to another; anything that would take a bridge away from its place is refused.
/// </remarks>
public sealed class TransferPlanner(Config config, EntryLocations locations, IPathService path, AccessTree tree, AppAddresses appAddresses,
    TransferTexts texts, NameTexts nameTexts, Preferences.Resolution.EntryOptions entryOptions)
{
    /// <param name="withOthers">Whether redirects come into the directory too, so that there is something to do even if all entries are in it.</param>
    /// <exception cref="OperationCanceledException">If it was cancelled, which is looked at before each entry.</exception>
    public TransferPlan Plan(ClaimsPrincipal user, TransferKind kind, string physicalTarget, IReadOnlyList<string> virtualPaths,
        CancellationToken cancellationToken, bool withOthers = false)
    {
        // Everything inside the selected directories asks about the same folders: read their configuration once
        using IDisposable scope = ConfigReadScope.Begin();
        if (kind != TransferKind.Delete)
            CheckTarget(user, physicalTarget);

        // Something inside a selected directory travels with it, so it is not an entry of its own
        List<TransferItem> selected = ResolveEntries(user, virtualPaths);
        List<TransferItem> items = [..selected.Where(item => !selected.Any(other => other.IsDirectory && IsInside(item.Source, other.Source)))];

        if (kind != TransferKind.Delete)
            items = CheckAgainstTarget(kind, physicalTarget, items, withOthers);

        // Everything inside the selected directories counts as well
        bool leftOutUnreadable = false;
        List<TransferItem> planned = [];
        foreach (TransferItem item in items)
        {
            string? destination = kind == TransferKind.Delete ? null : Path.Combine(physicalTarget, item.Name);
            planned.Add(CheckTree(user, kind, What(kind), item, destination, ref leftOutUnreadable, cancellationToken));
        }

        return new TransferPlan(planned, leftOutUnreadable);
    }

    /// <summary>
    /// Checks that the user may rename the (known) entry to <paramref name="destination"/>: the same as moving it there. Throws a
    /// <see cref="TransferException"/> if not. Must run under the locks of the entry, its new name and the configuration of its
    /// directory (<see cref="EntryLocks"/>), together with the renaming.
    /// </summary>
    /// <exception cref="OperationCanceledException">If it was cancelled, which is looked at before each entry.</exception>
    public void CheckRename(ClaimsPrincipal user, string source, bool isDirectory, string destination, CancellationToken cancellationToken)
    {
        using IDisposable scope = ConfigReadScope.Begin();
        bool leftOutUnreadable = false;
        _ = CheckTree(user, TransferKind.Move, WhatIsDone.Rename, new TransferItem(source, Path.GetFileName(destination), isDirectory),
            destination, ref leftOutUnreadable, cancellationToken);
    }

    /// <summary>Whether <paramref name="inner"/> is somewhere below <paramref name="outer"/> among the entries (also across bridges).</summary>
    private bool IsInside(string inner, string outer)
        => !TransferPaths.IsSame(inner, outer) && locations.IsSameOrInside(inner, outer);

    private static WhatIsDone What(TransferKind kind) => kind switch
    {
        TransferKind.Copy => WhatIsDone.Copy,
        TransferKind.Move => WhatIsDone.Move,
        _ => WhatIsDone.Delete
    };

    /// <summary>Checks that the user may know what is in the directory something is put into.</summary>
    /// <exception cref="TransferException">If not.</exception>
    public void CheckTarget(ClaimsPrincipal user, string physicalTarget)
    {
        // A directory the user can't know of is answered like one that doesn't exist. Putting something into one they may not read would
        // tell them which names are taken in it, so they must be able to open it.
        if (!Directory.Exists(physicalTarget) || !tree.IsKnown(user, physicalTarget))
            throw new TransferException(StatusCodes.Status404NotFound, texts.TargetMissing);
        if (!tree.GetAccess(user, physicalTarget).CanRead)
            throw new TransferException(StatusCodes.Status403Forbidden, texts.NoReadAccessToTarget);
    }

    private List<TransferItem> ResolveEntries(ClaimsPrincipal user, IReadOnlyList<string> virtualPaths)
    {
        // Found all together: the selected entries are mostly in the same directory, which is then listed once instead of once per entry
        IReadOnlyList<FileSystemInfo?> found = path.FindEntries(virtualPaths);
        List<TransferItem> entries = [];
        for (int i = 0; i < virtualPaths.Count; i++)
        {
            // The user selected it, so they know the path. Whether it is gone or hidden from them now, it is answered the same.
            // (Whether they may read it is checked with the rest of it.)
            if (virtualPaths[i] == "" || found[i] is not { } entry || !tree.IsKnown(user, entry))
                throw new TransferException(StatusCodes.Status409Conflict, $"'{virtualPaths[i]}' no longer exists.");

            // (A bridge has its virtual name, not that of its physical directory)
            entries.Add(new TransferItem(entry.FullName, locations.NameOf(entry.FullName), entry is DirectoryInfo));
        }

        return entries;
    }

    /// <summary>
    /// Makes sure the entries can go into the target directory: not into themselves, not all of them already there, no name clashes.
    /// Returns the entries that actually have to be transferred (when moving, those already in the target directory stay where they are).
    /// </summary>
    private List<TransferItem> CheckAgainstTarget(TransferKind kind, string physicalTarget, List<TransferItem> items, bool withOthers)
    {
        foreach (TransferItem item in items)
        {
            if (item.IsDirectory && locations.IsSameOrInside(physicalTarget, item.Source))
                throw new TransferException(StatusCodes.Status400BadRequest, texts.IntoItself(What(kind), item.Name));
        }

        if (!withOthers && items.All(item => TransferPaths.IsSame(locations.ParentOf(item.Source)!, physicalTarget)))
            throw new TransferException(StatusCodes.Status400BadRequest, texts.AlreadyHere);

        if (kind == TransferKind.Move)
            items = [..items.Where(item => !TransferPaths.IsSame(locations.ParentOf(item.Source)!, physicalTarget))];

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (TransferItem item in items)
        {
            if (!names.Add(item.Name))
                throw new TransferException(StatusCodes.Status409Conflict, texts.SameNameTwice(item.Name));
            // The target is a directory the user may read, so they can see what is taken (a bridge in it too)
            if (!locations.IsFree(Path.Combine(physicalTarget, item.Name)))
                throw new TransferException(StatusCodes.Status409Conflict, $"'{item.Name}' already exists in this directory.");
        }

        return items;
    }

    /// <summary>
    /// Checks the (known) entry and everything inside it. Stops at the first thing that may not be done. The entry itself must be readable.
    /// For a copy, entries inside it that the user may not read are left out (and <paramref name="leftOutUnreadable"/> says so); for
    /// anything else they make it fail, as they would be moved or deleted with the rest, unseen. Entries the user doesn't know of at all
    /// (<see cref="WalkedEntry.IsHidden"/>) are left out of a copy, stay behind in a move and go with a delete, without a word.
    /// </summary>
    /// <param name="what">What is done, for the messages.</param>
    /// <param name="destination">Physical path the entry will have afterwards; null if it goes away (delete).</param>
    /// <returns>The item, for a copy with the <see cref="TransferItem.Contents"/> to copy.</returns>
    private TransferItem CheckTree(ClaimsPrincipal user, TransferKind kind, WhatIsDone what, TransferItem item, string? destination,
        ref bool leftOutUnreadable, CancellationToken cancellationToken)
    {
        FileSystemInfo root = item.IsDirectory ? new DirectoryInfo(item.Source) : new FileInfo(item.Source);
        EntryAccessInfo rootAccess = tree.GetAccess(user, item.Source, item.IsDirectory);
        if (!rootAccess.CanRead)
            throw new TransferException(StatusCodes.Status403Forbidden,
                texts.NoReadAccess(tree.Display(item.Source), what));

        CheckEntry(user, kind, what, root, rootAccess, destination);
        // ...with a name that no redirect of the directory it goes into has (what is inside it goes into a directory of its own)
        if (destination is not null && entryOptions.IsShortNameIn(user, Path.GetDirectoryName(destination)!, Path.GetFileName(destination)))
            throw new TransferException(StatusCodes.Status400BadRequest, nameTexts.TakenByRedirect(Path.GetFileName(destination)));
        if (!item.IsDirectory)
            return item;

        TransferItem checkedItem = CheckContents(user, kind, what, item, root, destination, ref leftOutUnreadable, cancellationToken);
        // A bridge stays where the configuration puts it. Asked once everything inside is known to be readable, as the reason may name it.
        if (kind != TransferKind.Copy && tree.FixedPlaceReason(user, item.Source) is { } fixedPlace)
            throw new TransferException(StatusCodes.Status403Forbidden, fixedPlace);
        return checkedItem;
    }

    /// <summary>The part of <see cref="CheckTree"/> about what is inside the directory.</summary>
    private TransferItem CheckContents(ClaimsPrincipal user, TransferKind kind, WhatIsDone what, TransferItem item, FileSystemInfo root,
        string? destination, ref bool leftOutUnreadable, CancellationToken cancellationToken)
    {
        List<InsideEntry> contents = [];
        List<string> hidden = [];
        try
        {
            foreach (WalkedEntry walked in tree.Walk(user, (DirectoryInfo)root))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // What the user doesn't know of: not copied, left where it is by a move, and deleted with the rest, all without a word (a
                // message would tell them it is there). A rename takes it along, as the directory itself is renamed.
                if (walked.IsHidden)
                {
                    if (kind == TransferKind.Move)
                        hidden.Add(walked.RelativePath);
                    continue;
                }

                // The archive of one that is left zipped as it is damaged, which only an admin deletes (TransferService): it goes with its folder
                if (kind == TransferKind.Delete && tree.CanManageConfiguration(user) && IsArchiveOfItsDirectory(walked.Entry))
                    continue;

                // Its name is no secret (it is listed in a directory the user may read), but what is in it is
                if (!walked.Access.CanRead)
                {
                    if (kind != TransferKind.Copy)
                        throw new TransferException(StatusCodes.Status403Forbidden,
                            texts.NoReadAccessInside(tree.Display(walked.Entry.FullName), tree.Display(item.Source), what));

                    leftOutUnreadable = true;
                    continue;
                }

                string? entryDestination = destination is null ? null : Path.Combine(destination, walked.RelativePath);
                CheckEntry(user, kind, what, walked.Entry, walked.Access, entryDestination);
                contents.Add(new InsideEntry(walked.Entry.FullName, walked.RelativePath, walked.Entry is DirectoryInfo));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new TransferException(StatusCodes.Status500InternalServerError,
                texts.ServerCantRead(tree.Display(item.Source), what));
        }

        return item with { Contents = contents, StaysBehind = hidden };
    }

    private bool IsArchiveOfItsDirectory(FileSystemInfo entry)
        => entry is FileInfo { DirectoryName: { } directory } && (locations.IsShownDirectory(directory)
            ? ZippedFolders.ArchivedFolder.IsArchiveFileName(entry.Name)
            : ZippedFolders.ArchivedFolders.ArchiveFileOf(directory) == entry.FullName);

    private void CheckEntry(ClaimsPrincipal user, TransferKind kind, WhatIsDone what, FileSystemInfo entry, EntryAccessInfo access, string? destination)
    {
        string display = tree.Display(entry.FullName);
        // Deleting a link only removes the link, so it is harmless, but copying one would follow it out of the root
        if (kind != TransferKind.Delete && PathService.IsLink(entry))
            throw new TransferException(StatusCodes.Status400BadRequest, texts.IsALink(display, what));

        // What is moved, renamed or deleted goes away from where it is
        if (kind != TransferKind.Copy && !access.CanDelete)
            throw new TransferException(StatusCodes.Status403Forbidden, texts.CantDo(what, display));

        // ...and what is copied, moved or renamed comes into existence where it goes
        if (destination is not null && !tree.GetAccess(user, destination).CanCreate)
            throw new TransferException(StatusCodes.Status403Forbidden, texts.CantCreate(tree.Display(destination)));

        // ...at an address that stays usable
        if (destination is not null && config.Limits.IsTooLong(locations.ToVirtualPath(destination)))
            throw new TransferException(StatusCodes.Status400BadRequest, nameTexts.PathTooLong(tree.Display(destination), config.Limits.MaxPathBytes));

        // ...and with a name that no address of the app takes (at the root, where the app's pages may be)
        if (destination is not null && appAddresses.TakesNewEntry(locations.ToVirtualPath(destination)))
            throw new TransferException(StatusCodes.Status400BadRequest, nameTexts.TakenByTheApp(Path.GetFileName(destination)));
    }
}
