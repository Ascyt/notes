using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.Selection;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Redirects;

namespace Notes.Features.Components.SelectedRedirects;

/// <summary>A redirect that can be selected, as it is now.</summary>
/// <param name="Name">With the directory and the short name as they are written there.</param>
/// <param name="PhysicalDirectory">The directory it is in.</param>
public sealed record FoundRedirect(SelectedRedirect Name, string PhysicalDirectory, Preferences.Options.Redirect Redirect)
{
    /// <summary>Whether it is the user's own, so that changing it changes nothing for anyone else.</summary>
    public bool IsOwn => Name.Source == OptionSource.User;
}

/// <summary>Why redirects can't be changed, and the status a request that would change them is answered with.</summary>
public sealed record RedirectRefusal(int StatusCode, string Reason);

/// <summary>Finds redirects by their names as the user can select them, and says whether they may change them (docs/preferences/redirects.md).</summary>
public sealed class SelectedRedirectFinder(IPathService path, EntryLocations locations, AccessTree tree, RedirectListing listing,
    SelectedRedirectTexts texts)
{
    /// <summary>
    /// Each redirect, or null for one that isn't there for the user: its directory is gone or can't be opened, or it isn't listed for them. Which of these it
    /// is isn't told. One of another layer than the one it was selected in isn't the one that was selected.
    /// </summary>
    public IReadOnlyList<FoundRedirect?> Find(ClaimsPrincipal user, IReadOnlyList<RedirectName> names)
    {
        // Mostly many of the same directory
        Dictionary<string, (string Physical, string Virtual, IReadOnlyDictionary<string, ResolvedRedirect> Redirects)?> directories
            = new(StringComparer.OrdinalIgnoreCase);
        return [.. names.Select(name =>
        {
            if (!directories.TryGetValue(name.Directory, out var directory))
                directories[name.Directory] = directory = RedirectsIn(user, name.Directory);
            return directory is { } found && found.Redirects.TryGetValue(name.ShortName, out ResolvedRedirect? resolved)
                   && (name is not SelectedRedirect selected || selected.Source == resolved.Source)
                ? new FoundRedirect(new SelectedRedirect(found.Virtual, resolved.ShortName, resolved.Source), found.Physical, resolved.Redirect)
                : null;
        })];
    }

    /// <summary>Why the user can't change one of the redirects (pin, move or delete it), or null if they can.</summary>
    public RedirectRefusal? WhyNotChanged(ClaimsPrincipal user, IEnumerable<FoundRedirect> redirects)
    {
        HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
        foreach (FoundRedirect redirect in redirects)
        {
            if (redirect.Name.Source == OptionSource.Forced)
                return new RedirectRefusal(StatusCodes.Status409Conflict, texts.Forced);
            if (redirect.Name.Source == OptionSource.Options)
                _ = directories.Add(redirect.PhysicalDirectory);
        }
        return directories.Any(directory => !MayChangeForEveryone(user, directory))
            ? new RedirectRefusal(StatusCodes.Status403Forbidden, texts.CantChange) : null;
    }

    /// <summary>Whether the user may add, change and remove redirects for everyone in the directory (physical).</summary>
    public bool MayChangeForEveryone(ClaimsPrincipal user, string physicalDirectory)
        => tree.GetConfigAccess(user, physicalDirectory) == ConfigAccess.ReadAndWrite;

    /// <summary>Whether a directory the user moves keeps its configuration. (For others it isn't there, and goes away with the directory.)</summary>
    public bool MovesConfigurations(ClaimsPrincipal user) => tree.CanManageConfiguration(user);

    private (string, string, IReadOnlyDictionary<string, ResolvedRedirect>)? RedirectsIn(ClaimsPrincipal user, string directory)
    {
        if (path.ToPhysicalPath(directory) is not { } physical || !Directory.Exists(physical) || !tree.CanOpen(user, physical))
            return null;
        string virtualDirectory = locations.ToVirtualPath(physical);
        return (physical, virtualDirectory, listing.SelectableOf(user, physical, virtualDirectory));
    }
}
