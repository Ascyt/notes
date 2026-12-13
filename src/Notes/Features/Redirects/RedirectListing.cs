using System.Security.Claims;
using Notes.Features.Addresses;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Redirects;

/// <summary>A redirect listed in the listing of its directory (<c>"listed": true</c>).</summary>
/// <param name="Target">Where it leads, for the tooltip: a path of the notes from the root, or the address of another site.</param>
/// <param name="Href">The address its link leads to: the target itself, not through the keyword.</param>
public sealed record ListedRedirect(string Keyword, string Target, string Href, bool LeadsToOtherSite);

/// <summary>The redirects a listing shows (docs/preferences/redirects.md, In the listing), for whoever sees the listing.</summary>
public sealed class RedirectListing(EntryOptions options, AppAddresses app)
{
    /// <summary>The listed redirects of the directory for the user, by their keywords.</summary>
    public IReadOnlyList<ListedRedirect> Of(ClaimsPrincipal user, string physicalDirectory, string virtualDirectory)
    {
        string[] directoryNames = virtualDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries);
        List<ListedRedirect> listed = [];
        foreach (ResolvedRedirect resolved in options.RedirectsOf(user, physicalDirectory).Values.Where(resolved => resolved.Redirect.Listed))
        {
            string target = resolved.Redirect.To;
            if (RedirectTargets.KindOf(target) is RedirectTargetKind.OtherSite)
                listed.Add(new ListedRedirect(resolved.Keyword, target, target, LeadsToOtherSite: true));
            // (One that can't be followed, above the root or to the app's own addresses, isn't listed either)
            else if (RedirectTargets.PathOf(target, directoryNames) is { } names && !(names.Count > 0 && app.TakesPath(names[0])))
            {
                string path = string.Join('/', names);
                listed.Add(new ListedRedirect(resolved.Keyword, "/" + path, VirtualPaths.ToAddress(path), LeadsToOtherSite: false));
            }
        }

        return [.. listed.OrderBy(redirect => redirect.Keyword, StringComparer.OrdinalIgnoreCase)];
    }
}
