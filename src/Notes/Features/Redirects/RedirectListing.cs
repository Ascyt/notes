using System.Security.Claims;
using Notes.Features.Addresses;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Redirects;

/// <summary>A redirect as the listing and the runner show it: a link to its target.</summary>
/// <param name="DisplayName">What it is shown by in place of its keyword, or null where it has none.</param>
/// <param name="KeywordPath">The keyword with the path of its directory, as an entry of that name would have it.</param>
/// <param name="Target">Where it leads, to be read: a path of the notes from the root with its query, or the address of another site.</param>
/// <param name="Href">The address its link leads to: the target itself, not through the keyword.</param>
/// <param name="VirtualPath">The path of the notes it leads to, or null for another site.</param>
/// <param name="IsPinned">Whether it is listed under "Pinned", instead of under "Redirects".</param>
public sealed record RedirectLink(string Keyword, string KeywordPath, string? DisplayName, string Target, string Href, string? VirtualPath,
    bool IsPinned)
{
    public bool LeadsToOtherSite => VirtualPath is null;

    public string ShownName => DisplayName ?? Keyword;

    /// <summary>The icon of the kind of target (Font Awesome classes).</summary>
    public string Icon => LeadsToOtherSite ? "fa-solid fa-arrow-up-right-from-square" : "fa-solid fa-share";
}

/// <summary>The redirects of a directory as links: those its listing shows, and the one of a keyword (docs/preferences/redirects.md).</summary>
public sealed class RedirectListing(EntryOptions options, AppAddresses app)
{
    /// <summary>The listed redirects of the directory for the user, by their keywords.</summary>
    public IReadOnlyList<RedirectLink> Of(ClaimsPrincipal user, string physicalDirectory, string virtualDirectory)
        => [.. options.RedirectsOf(user, physicalDirectory).Values.Where(resolved => resolved.Redirect.Listed)
            .Select(resolved => LinkOf(resolved, virtualDirectory)).OfType<RedirectLink>()
            .OrderBy(redirect => redirect.Keyword, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The redirect of exactly the keyword (ignoring case) in the directory for the user, listed or not, or null if there is none.</summary>
    public RedirectLink? Find(ClaimsPrincipal user, string physicalDirectory, string virtualDirectory, string keyword)
        => options.RedirectsOf(user, physicalDirectory).TryGetValue(keyword, out ResolvedRedirect? resolved) ? LinkOf(resolved, virtualDirectory) : null;

    /// <summary>The redirect as a link, or null where it can't be followed: above the root, or to the app's own addresses.</summary>
    private RedirectLink? LinkOf(ResolvedRedirect resolved, string virtualDirectory)
    {
        (string target, string? displayName, bool isPinned) = (resolved.Redirect.To, resolved.Redirect.DisplayName, resolved.Redirect.Pinned);
        string keywordPath = virtualDirectory == "" ? resolved.Keyword : virtualDirectory + "/" + resolved.Keyword;
        if (RedirectTargets.KindOf(target) is RedirectTargetKind.OtherSite)
            return new RedirectLink(resolved.Keyword, keywordPath, displayName, target, target, VirtualPath: null, isPinned);
        if (RedirectTargets.PathOf(target, virtualDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries)) is not { } names
            || (names.Count > 0 && app.TakesPath(names[0])))
            return null;

        string path = string.Join('/', names);
        string query = RedirectTargets.QueryOf(target);
        return new RedirectLink(resolved.Keyword, keywordPath, displayName, "/" + path + query,
            VirtualPaths.ToAddress(path) + RedirectAddresses.Escape(query), path, isPinned);
    }
}
