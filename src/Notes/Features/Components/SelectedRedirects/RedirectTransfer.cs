using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.OptionChanges;
using Notes.Features.Components.Selection;
using Notes.Features.Components.Transfer;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Components.SelectedRedirects;

/// <summary>The redirects of a selection that is copied, moved or deleted.</summary>
/// <param name="ForEveryone">Whether they are for everyone in the new directory, and not only for the user. Nothing for deleting them.</param>
public sealed record RedirectsToTransfer(IReadOnlyList<SelectedRedirect> Selected, bool ForEveryone)
{
    public static RedirectsToTransfer None { get; } = new([], false);
}

/// <summary>
/// Copies, moves and deletes redirects, alone or together with the entries selected with them (<see cref="TransferService"/>): all of them, or
/// nothing (docs/usage/organizing.md, Selecting redirects).
/// </summary>
public sealed class RedirectTransfer(SelectedRedirectFinder finder, OptionWriter writer, TransferPlanner planner, FolderConfigStore configs,
    EntryLocations locations, IPathService path, EntryOptions options, EntryLocks entryLocks, NewEntryLocks newEntryLocks, LimitsConfig limits,
    SelectedRedirectTexts texts, TransferTexts transferTexts, ILogger<RedirectTransfer> logger)
{
    /// <summary>Without any entries. Nothing of it takes long, so it is no storage operation.</summary>
    /// <exception cref="EntriesBusyException">If something else holds one of the configurations for too long.</exception>
    public async Task<TransferResult> RunAloneAsync(ClaimsPrincipal user, TransferKind kind, string physicalTarget, RedirectsToTransfer redirects)
    {
        List<string> locked = [.. ChangedConfigurations(kind, redirects)];
        if (kind != TransferKind.Delete)
            locked.Add(configs.ConfigPathOf(physicalTarget)); // (so that no entry gets one of the names meanwhile either)
        using (await entryLocks.EnterOrRefuseAsync([.. locked]))
            try
            {
                _ = Write(user, kind, physicalTarget, redirects, entries: []);
                return TransferResult.Success;
            }
            catch (TransferException e)
            {
                return new TransferResult(e.StatusCode, e.Message);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "{kind} of {count} redirects into {target} failed", kind, redirects.Selected.Count, physicalTarget);
                return new TransferResult(StatusCodes.Status500InternalServerError,
                    transferTexts.FailedAndUndone(kind switch { TransferKind.Copy => WhatIsDone.Copy, TransferKind.Move => WhatIsDone.Move, _ => WhatIsDone.Delete }));
            }
    }

    /// <summary>The configurations (physical paths) that redirects are taken out of.</summary>
    public IEnumerable<string> ChangedConfigurations(TransferKind kind, RedirectsToTransfer redirects)
        => kind == TransferKind.Copy ? []
            : redirects.Selected.Where(redirect => redirect.Source == OptionSource.Options).Select(redirect => redirect.Directory)
                .Distinct(StringComparer.OrdinalIgnoreCase).Select(path.ToPhysicalPath).OfType<string>().Select(configs.ConfigPathOf);

    /// <summary>Whether any of them isn't in the directory yet.</summary>
    public bool AnyFromElsewhere(string physicalTarget, RedirectsToTransfer redirects)
        => redirects.Selected.Any(redirect => !IsSamePath(redirect.Directory, locations.ToVirtualPath(physicalTarget)));

    /// <summary>
    /// Does what <see cref="Check"/> finds, under the locks of the configurations. Returns what undoes it, for when the entries can't be
    /// transferred after all.
    /// </summary>
    /// <exception cref="TransferException">If it can't be done; nothing is changed then.</exception>
    public Action Write(ClaimsPrincipal user, TransferKind kind, string physicalTarget, RedirectsToTransfer redirects, IReadOnlyList<string> entries)
    {
        OptionEdit edit = Check(user, kind, physicalTarget, redirects, entries);
        OptionWriteResult written = writer.Write(user, edit, texts.ConfigurationInvalid);
        return written.Problem is { } problem ? throw new TransferException(StatusCodes.Status409Conflict, problem) : written.Undo;
    }

    /// <summary>What is to be written. Changes nothing.</summary>
    /// <param name="entries">The virtual paths of the entries that are transferred with them.</param>
    /// <exception cref="TransferException">For the first thing that keeps it from being done.</exception>
    public OptionEdit Check(ClaimsPrincipal user, TransferKind kind, string physicalTarget, RedirectsToTransfer redirects, IReadOnlyList<string> entries)
    {
        using IDisposable scope = ConfigReadScope.Begin();
        OptionEdit edit = writer.NewEdit();
        if (redirects.Selected.Count == 0)
            return edit;

        // As they are now: what was selected must still be what is there
        IReadOnlyList<FoundRedirect?> found = finder.Find(user, redirects.Selected);
        for (int i = 0; i < found.Count; i++)
            if (found[i] is null)
                throw new TransferException(StatusCodes.Status409Conflict, texts.Gone(redirects.Selected[i].ShortName));
        List<FoundRedirect> all = [.. found.OfType<FoundRedirect>()];
        if (kind != TransferKind.Copy && finder.WhyNotChanged(user, all) is { } refusal)
            throw new TransferException(refusal.StatusCode, refusal.Reason);

        // One in the configuration of a directory that goes too goes with it, if the configuration does: only admins move those
        if (kind == TransferKind.Delete || (kind == TransferKind.Move && finder.MovesConfigurations(user)))
            all.RemoveAll(redirect => !redirect.IsOwn && entries.Any(entry => IsSameOrInside(redirect.Name.Directory, entry)));

        if (kind != TransferKind.Delete)
            all = AddToTarget(user, kind, physicalTarget, redirects.ForEveryone, all, entries, edit);
        if (kind != TransferKind.Copy)
            foreach (FoundRedirect redirect in all)
                if (redirect.IsOwn)
                    edit.RemoveOwnRedirect(redirect.Name.Directory, redirect.Name.ShortName);
                else if (!edit.RemoveRedirect(redirect.PhysicalDirectory, redirect.Name.ShortName))
                    throw new TransferException(StatusCodes.Status409Conflict, texts.ConfigurationInvalid);
        return edit;
    }

    /// <summary>Adds them to the edit in the new directory. Returns those that come there: a move leaves those that are in it already.</summary>
    private List<FoundRedirect> AddToTarget(ClaimsPrincipal user, TransferKind kind, string physicalTarget, bool forEveryone, List<FoundRedirect> all,
        IReadOnlyList<string> entries, OptionEdit edit)
    {
        planner.CheckTarget(user, physicalTarget);
        string target = locations.ToVirtualPath(physicalTarget);
        List<FoundRedirect> fromElsewhere = [.. all.Where(redirect => !IsSamePath(redirect.Name.Directory, target))];
        if (entries.Count == 0 && fromElsewhere.Count == 0)
            throw new TransferException(StatusCodes.Status400BadRequest, transferTexts.AlreadyHere);
        List<FoundRedirect> coming = kind == TransferKind.Move ? fromElsewhere : all;
        if (coming.Count == 0)
            return coming;
        if (forEveryone && !finder.MayChangeForEveryone(user, physicalTarget))
            throw new TransferException(StatusCodes.Status403Forbidden, texts.CantAddForEveryone);
        if (!forEveryone && options.WhyNotSavedForUser(user) is { } notForUser)
            throw new TransferException(StatusCodes.Status409Conflict, notForUser);

        // Each name must be free: of what comes with them, of entries (also one on its way there), and of other redirects
        HashSet<string> names = new(entries.Select(entry => entry[(entry.LastIndexOf('/') + 1)..]), StringComparer.OrdinalIgnoreCase);
        foreach (string shortName in coming.Select(redirect => redirect.Name.ShortName))
        {
            if (!names.Add(shortName))
                throw new TransferException(StatusCodes.Status409Conflict, transferTexts.SameNameTwice(shortName));
            if (options.IsShortNameIn(user, physicalTarget, shortName) || !newEntryLocks.IsFree(Path.Combine(physicalTarget, shortName)))
                throw new TransferException(StatusCodes.Status409Conflict, texts.NameTaken(shortName));
        }
        if (OptionEdit.HasNoRoomFor(forEveryone ? configs.Get(physicalTarget).Config?.Options : options.PreferencesOf(user)?.OptionsOf(target),
                coming.Select(redirect => redirect.Name.ShortName)))
            throw new TransferException(StatusCodes.Status400BadRequest, texts.TooMany(RedirectTargets.MaxPerBlock));

        foreach (FoundRedirect redirect in coming)
        {
            Redirect there = redirect.Redirect with { To = TargetFrom(target, redirect) };
            if (!forEveryone)
                edit.SetOwnRedirect(target, redirect.Name.ShortName, there);
            else if (!edit.AddRedirect(physicalTarget, redirect.Name.ShortName, there))
                throw new TransferException(StatusCodes.Status409Conflict, texts.ConfigurationInvalid);
        }
        return coming;
    }

    /// <summary>
    /// The target as it is written in the new directory (virtual path) to lead to the same place: a path from the old directory becomes one from the
    /// root, unless it leads there from the new one too.
    /// </summary>
    private string TargetFrom(string newDirectory, FoundRedirect redirect)
    {
        string to = redirect.Redirect.To;
        if (RedirectTargets.KindOf(to) is not RedirectTargetKind.FromDirectory)
            return to;
        List<string> leadsTo = RedirectTargets.PathOf(to, NamesOf(redirect.Name.Directory))!;
        if (RedirectTargets.PathOf(to, NamesOf(newDirectory)) is { } fromThere && fromThere.SequenceEqual(leadsTo, StringComparer.Ordinal))
            return to;
        string fromRoot = "/" + string.Join('/', leadsTo) + RedirectTargets.QueryOf(to);
        return RedirectTargets.KindOf(fromRoot, limits.MaxPathBytes) is not null ? fromRoot
            : throw new TransferException(StatusCodes.Status400BadRequest, texts.TargetTooLong(redirect.Name.ShortName));
    }

    private static string[] NamesOf(string virtualPath) => virtualPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static bool IsSamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string inner, string outer)
        => IsSamePath(inner, outer) || inner.StartsWith(outer + "/", StringComparison.OrdinalIgnoreCase);
}
