using System.Security.Claims;
using Notes.Features.Addresses;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Redirects;

/// <summary>Where an address leads once its redirects are followed (<see cref="RedirectFollower.Follow"/>).</summary>
/// <param name="VirtualPath">The path of the app it leads to (the one followed, if no redirect was in it).</param>
/// <param name="LookupFrom">How many names at the start of <see cref="VirtualPath"/> came from a target, and aren't looked up as short names.</param>
/// <param name="Stopped">Whether a name on the way wasn't found (it may be in an archived directory that is zipped), so that what came after it
/// wasn't looked up as short names.</param>
/// <param name="Query">The query of the targets in the app that were followed, from the "?" on, or "". The address's own isn't in it.</param>
/// <param name="OtherSite">The address of another site it leads to instead, or null.</param>
/// <param name="LeadsNowhere">Whether it goes on after a <c>mailto:</c> target, which takes nothing after it: answered like a missing path.</param>
public sealed record FollowedAddress(string VirtualPath, int LookupFrom, bool Stopped, string Query = "",
    string? OtherSite = null, bool LeadsNowhere = false);

/// <summary>
/// Follows the redirects in an address (docs/preferences/redirects.md, How an address is followed): one name at a time from the root, each
/// looked up among the redirects of the directory it is in before it is looked up as an entry. Asks for no permission: a redirect is
/// followed for everyone who opens its address.
/// </summary>
public sealed class RedirectFollower(IPathService paths, EntryOptions options, ExposedFolders exposed, AppAddresses app)
{
    /// <param name="virtualPath">The path of the address (without "/" at the start).</param>
    /// <param name="lookupFrom">How many of its names at the start aren't looked up as short names (they came from a target): 0 for an address
    /// as it was opened, the <see cref="FollowedAddress.LookupFrom"/> of an earlier follow to go on with it.</param>
    /// <param name="query">The <see cref="FollowedAddress.Query"/> of an earlier follow.</param>
    public FollowedAddress Follow(ClaimsPrincipal user, string virtualPath, int lookupFrom = 0, string query = "")
    {
        List<string> names = [.. virtualPath.Split('/', StringSplitOptions.RemoveEmptyEntries)];
        int index = 0;
        string currentDirectory = paths.ToPhysicalPath("")!;
        // Without a redirect, the address stays as it was written, also where it isn't a path of the app ("a//b")
        bool redirected = false;
        string Path() => redirected ? string.Join('/', names) : virtualPath;

        while (index < names.Count)
        {
            string name = names[index];
            string walked = string.Join('/', names.Take(index));

            // Looked up among the short names of the directory, unless the name came from a target (redirects never chain at the same name)
            if (index >= lookupFrom && exposed.IsExposed(walked) && Directory.Exists(currentDirectory)
                && options.RedirectsOf(user, currentDirectory).TryGetValue(name, out ResolvedRedirect? redirect)
                && Followed(names, index, redirect.Redirect.To) is { } followed)
            {
                if (followed.OtherSite is not null || followed.LeadsNowhere)
                    return followed;

                // Walked again from the root: what was walked is known to this request, so it costs nothing more
                names = [.. followed.VirtualPath.Split('/', StringSplitOptions.RemoveEmptyEntries)];
                lookupFrom = followed.LookupFrom;
                // (The later redirect is the closer one to what is opened)
                query = RedirectAddresses.Merge(query, followed.Query);
                redirected = true;
                index = 0;
                currentDirectory = paths.ToPhysicalPath("")!;
                continue;
            }

            // Not a short name: an entry, as always. Where none is found, nothing after it can be a short name either.
            if (paths.ToPhysicalPath(walked == "" ? name : walked + "/" + name) is not { } entry)
                return new FollowedAddress(Path(), lookupFrom, Stopped: true, query);
            currentDirectory = entry;
            index++;
        }

        return new FollowedAddress(Path(), lookupFrom, Stopped: false, query);
    }

    /// <summary>
    /// The address with the name at <paramref name="index"/> (and what came before it) replaced by the target, or null for a target that can't
    /// be followed: one above the root, or one of the app's own addresses (only a configuration edited by hand can have them).
    /// </summary>
    private FollowedAddress? Followed(List<string> names, int index, string target)
    {
        List<string> rest = names[(index + 1)..];
        switch (RedirectTargets.KindOf(target))
        {
            case RedirectTargetKind.OtherSite:
                if (rest.Count == 0)
                    return new FollowedAddress("", 0, false, OtherSite: target);
                if (target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                    return new FollowedAddress("", 0, false, LeadsNowhere: true);
                return new FollowedAddress("", 0, false, OtherSite: WithPath(target, rest));

            case RedirectTargetKind.FromRoot or RedirectTargetKind.FromDirectory:
                return RedirectTargets.PathOf(target, names[..index]) is { } leadsTo
                    ? Within(leadsTo, rest, RedirectAddresses.Escape(RedirectTargets.QueryOf(target)))
                    : null;

            default:
                return null;
        }
    }

    /// <summary>A target in the app, with what is left of the address after it; the target's names aren't looked up as short names again.</summary>
    private FollowedAddress? Within(IReadOnlyList<string> target, List<string> rest, string query)
        => target.Count > 0 && app.TakesPath(target[0])
            ? null
            : new FollowedAddress(string.Join('/', target.Concat(rest)), target.Count, false, query);

    /// <summary>What is left of the address put at the end of the path of another site's address, before its query and fragment.</summary>
    private static string WithPath(string target, List<string> rest)
    {
        int end = target.IndexOfAny(['?', '#']);
        string address = end < 0 ? target : target[..end];
        string after = end < 0 ? "" : target[end..];
        return address.TrimEnd('/') + "/" + string.Join('/', rest.Select(Uri.EscapeDataString)) + after;
    }
}
