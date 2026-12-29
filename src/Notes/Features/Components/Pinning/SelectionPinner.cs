using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.SelectedRedirects;
using Notes.Features.Components.Selection;
using Notes.Features.Components.Transfer;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Components.Pinning;

/// <summary>Body of <c>?pin</c> and <c>?unpin</c>: the version of the selection the page showed when the user clicked.</summary>
public sealed record PinRequest([property: JsonRequired] long Version);

/// <summary>
/// Pins or unpins what the user selected in a directory, for themselves or for everyone (docs/usage/organizing.md, Pinning): all of it, or
/// nothing. The selection stays as it is.
/// </summary>
public sealed class SelectionPinner(ISelectionService selection, IPathService path, EntryLocations locations, AccessTree tree, EntryOptions options,
    PinOffers offers, PinWriter writer, SelectedRedirectFinder redirectFinder, SelectedRedirectTexts redirectTexts, EntryLocks entryLocks, FolderConfigStore configs, PasswordLocks passwordLocks, PasswordGate passwordGate,
    PinTexts texts, TransferTexts transferTexts, SelectionTexts selectionTexts, EntryTexts entryTexts, ConfigTexts configTexts,
    ILogger<SelectionPinner> logger)
{
    public async Task<IActionResult> RunAsync(EntryRequest request, bool pins)
    {
        if (request.Value is not ("everyone" or "me"))
            return Failed(StatusCodes.Status400BadRequest, entryTexts.InvalidRequest);
        bool forEveryone = request.Value == "everyone";
        if (!Directory.Exists(request.PhysicalPath))
            return Failed(StatusCodes.Status404NotFound, entryTexts.DirectoryNotFound);
        if (UserClaims.IdOf(request.User) is not { } userId)
            return Failed(StatusCodes.Status403Forbidden, texts.LoginRequired);
        if (await request.ReadJsonAsync<PinRequest>() is not { } sent)
            return Failed(StatusCodes.Status400BadRequest, entryTexts.InvalidRequest);

        SelectionSnapshot selected = selection.Get(userId);
        // As for a transfer: the password is asked for first, and the request sent again
        foreach (string virtualPath in selected.Paths.Concat(selected.Redirects.Select(redirect => redirect.Directory).Distinct()))
            if (path.ToPhysicalPath(virtualPath) is { } physical && passwordLocks.FirstLocked(physical) is { } locked)
                return passwordGate.Refusal(request.Context, locked, physical);
        if (selected.Busy)
            return Failed(StatusCodes.Status409Conflict, selectionTexts.TransferInProgress);
        if (selected.Version != sent.Version)
            return Failed(StatusCodes.Status409Conflict, transferTexts.SelectionChanged);
        if (selected.IsEmpty)
            return Failed(StatusCodes.Status400BadRequest, transferTexts.NothingSelected);
        string directory = locations.ToVirtualPath(request.PhysicalPath);
        if (selected.Paths.Select(ParentOf).Concat(selected.Redirects.Select(redirect => redirect.Directory))
            .Any(parent => !string.Equals(parent, directory, StringComparison.OrdinalIgnoreCase)))
            return Failed(StatusCodes.Status400BadRequest, texts.NotInThisDirectory);

        // The configurations that change: nothing else writes them meanwhile (as when they are saved, and when files come and go)
        List<string> changedConfigurations = forEveryone
            ? [.. selected.Paths.Select(path.ToPhysicalPath).OfType<string>().Select(PathOfConfiguration).Distinct()] : [];
        if (selected.Redirects.Any(redirect => redirect.Source == OptionSource.Options))
            changedConfigurations.Add(configs.ConfigPathOf(request.PhysicalPath));
        using (await entryLocks.EnterOrRefuseAsync([.. changedConfigurations]))
            return Pin(request.User, selected, pins, forEveryone);
    }

    private IActionResult Pin(ClaimsPrincipal user, SelectionSnapshot selected, bool pins, bool forEveryone)
    {
        IReadOnlyList<string> virtualPaths = selected.Paths;
        // (Mostly in the same folder: its configuration is read once. What is written ends the scope's use of it)
        List<SelectedPin> changed;
        List<FoundRedirect> redirects;
        using (ConfigReadScope.Begin())
        {
            IReadOnlyList<FileSystemInfo?> found = path.FindEntries(virtualPaths);
            if (found.Any(entry => entry is null))
                return Failed(StatusCodes.Status404NotFound, texts.EntryGone);
            if (found.Any(entry => !tree.CanOpen(user, entry!)))
                return Failed(StatusCodes.Status403Forbidden, texts.NoReadAccess);
            List<SelectedPin> all = [.. found.Select((entry, i) =>
            {
                PinnableEntry pinnable = new(entry!.FullName, entry is DirectoryInfo);
                return new SelectedPin(virtualPaths[i], pinnable, options.PinOf(user, pinnable.PhysicalPath, pinnable.IsDirectory));
            })];

            IReadOnlyList<FoundRedirect?> foundRedirects = redirectFinder.Find(user, selected.Redirects);
            for (int i = 0; i < foundRedirects.Count; i++)
                if (foundRedirects[i] is null)
                    return Failed(StatusCodes.Status409Conflict, redirectTexts.Gone(selected.Redirects[i].ShortName));
            redirects = [.. foundRedirects.OfType<FoundRedirect>()];
            if (redirectFinder.WhyNotChanged(user, redirects) is { } refusal)
                return Failed(refusal.StatusCode, refusal.Reason);
            // Those that are so already stay as they are
            redirects.RemoveAll(redirect => redirect.Redirect.Pinned == pins);

            if (forEveryone && !offers.MayChangeForEveryone(user, [.. all.Select(one => one.Entry)]))
                return Failed(StatusCodes.Status403Forbidden, texts.CantChangeConfiguration);

            changed = pins ? all : [.. all.Where(one => one.Pin.IsPinned)];
            if (changed.Any(one => one.Pin.IsForced))
                return Failed(StatusCodes.Status409Conflict, texts.Forced);
            if (!forEveryone && changed.Count > 0 && options.WhyNotSavedForUser(user) is { } notForUser)
                return Failed(StatusCodes.Status409Conflict, notForUser);
        }

        try
        {
            return writer.Write(user, pins, forEveryone, changed, redirects) is { } problem
                ? Failed(StatusCodes.Status409Conflict, problem) : new NoContentResult();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not save the pins of {count} selected entries and redirects", changed.Count + redirects.Count);
            return Failed(StatusCodes.Status500InternalServerError, configTexts.CantBeWritten);
        }
    }

    /// <summary>The configuration that has the options of the entry (physical path): a directory's own, a file's in that of its directory.</summary>
    private string PathOfConfiguration(string physicalPath)
        => configs.ConfigPathOf(Directory.Exists(physicalPath) ? physicalPath : Path.GetDirectoryName(physicalPath)!);

    private static string ParentOf(string virtualPath)
        => virtualPath.LastIndexOf('/') is >= 0 and int end ? virtualPath[..end] : "";

    private static ObjectResult Failed(int statusCode, string message) => new(message) { StatusCode = statusCode };
}
