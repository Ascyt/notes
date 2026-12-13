using System.Text;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Bridges;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Redirects;
using Notes.Pages.Browse;

namespace Notes.Features.Runner;

/// <summary>
/// Answers where a runner query leads from the entry (<c>GET /docs?runner=us/view</c>): from the directory, or from the folder of the file. The
/// answer is JSON (<see cref="RunnerAnswer"/>): the address to go to, and what the last part matches, best first, which the page lists under the
/// field while it is typed; or 404 if it leads nowhere. The page goes there itself. See <see cref="RunnerResolver"/> for how a query is followed.
/// </summary>
public sealed class RunnerHandler(RunnerResolver resolver, EntryLocations locations, IPathService path, LimitsConfig limits,
    Listing.ListingArranger arranger) : IEntryGetAction
{
    public const string RunnerParameter = "runner";

    /// <summary>At most this many matches are listed: a short query in a large directory matches most of it, with every key typed.</summary>
    public const int MaxResults = 100;

    public string Parameter => RunnerParameter;

    /// <summary>What may be seen of each directory on the way is checked there.</summary>
    public AccessNeeded Needs => AccessNeeded.Known;

    public Task<IActionResult> GetAsync(EntryRequest request)
    {
        string query = request.Value.Trim();
        // A query is a path of names, at most; anything longer can't lead anywhere a path could
        if (query.Length == 0 || Encoding.UTF8.GetByteCount(query) > limits.MaxPathBytes)
            return Task.FromResult<IActionResult>(new BadRequestResult());

        string startDirectory = Directory.Exists(request.PhysicalPath) ? request.PhysicalPath : locations.ParentOf(request.PhysicalPath)!;
        RunnerResult result = resolver.Resolve(request.User, VirtualPathOf(startDirectory), query);
        if (result.Redirect is { } redirect)
            return Task.FromResult<IActionResult>(new JsonResult(AnswerOf(request, redirect, result.Matches)));
        if (result.VirtualPath is not { } found)
            return Task.FromResult<IActionResult>(new NotFoundResult());

        // Ending with .. or . (or listing an empty directory) nothing is matched: the directory it goes to is the one result
        IEnumerable<RunnerAnswerEntry> results = result.Matches.Count == 0
            ? [new RunnerAnswerEntry(AddressOf(found), PathOf(found), CompletionOf(found, canGoInto: true), NameOf(found), NameOf(found),
                EntryIcons.Directory, PasswordLocked: false)]
            : result.Matches.Take(MaxResults).Select(match => EntryOf(request, match));
        // (Where it goes is the first match, as its link has it)
        RunnerAnswer answer = new(result.Matches.Count == 0 ? AddressOf(found) : LinkOf(request, result.Matches[0]), PathOf(found), [.. results],
            result.Matches.Count > MaxResults);
        return Task.FromResult<IActionResult>(new JsonResult(answer));
    }

    /// <summary>
    /// The answer where the last part is the keyword of a redirect: that first, then what it matches. Tab completes to its target, if that is a
    /// directory that can be gone into.
    /// </summary>
    private RunnerAnswer AnswerOf(EntryRequest request, RedirectLink redirect, IReadOnlyList<RunnerCandidate> matches)
    {
        string path = PathOf(redirect.KeywordPath);
        string completion = redirect.VirtualPath is { } target && resolver.CanGoInto(request.User, target) ? CompletionOf(target, canGoInto: true) : path;
        RunnerAnswerEntry entry = new(redirect.Href, path, completion, redirect.Keyword, redirect.ShownName, redirect.Icon, PasswordLocked: false,
            LeadsTo: redirect.Target);
        return new RunnerAnswer(redirect.Href, path, [entry, .. matches.Take(MaxResults).Select(match => EntryOf(request, match))],
            matches.Count > MaxResults);
    }

    private RunnerAnswerEntry EntryOf(EntryRequest request, RunnerCandidate match)
        => new(LinkOf(request, match), PathOf(match.VirtualPath), CompletionOf(match.VirtualPath, match.CanGoInto), match.Name, match.ShownName,
            match.Group == RunnerEntryGroup.Directory ? EntryIcons.Directory : EntryIcons.OfFile(match.Name), match.PasswordLocked);

    /// <summary>The address of a match as the listing links it: a Markdown file to its editor where <c>openMarkdownIn</c> says so.</summary>
    private string LinkOf(EntryRequest request, RunnerCandidate match)
        => match.Group != RunnerEntryGroup.Directory && !match.PasswordLocked && path.ToPhysicalPath(match.VirtualPath) is { } physicalPath
           && arranger.OpensInEditor(request.User, physicalPath)
            ? AddressOf(match.VirtualPath) + "?edit"
            : AddressOf(match.VirtualPath);

    private static string NameOf(string virtualPath) => virtualPath == "" ? "/" : virtualPath[(virtualPath.LastIndexOf('/') + 1)..];

    private static string AddressOf(string virtualPath) => VirtualPaths.ToAddress(virtualPath == "" ? "." : virtualPath);

    /// <summary>The path as a query from the root (<c>/docs</c>).</summary>
    private static string PathOf(string virtualPath) => "/" + virtualPath;

    /// <summary>
    /// What Tab puts in the field: the path, with a <c>/</c> after a directory the runner can go into, so that what is in it is listed at once
    /// (<c>/docs/</c>). The root stays <c>/</c>, which is the root itself.
    /// </summary>
    private static string CompletionOf(string virtualPath, bool canGoInto)
        => canGoInto && virtualPath != "" ? PathOf(virtualPath) + "/" : PathOf(virtualPath);

    /// <summary>The virtual path of the directory as the listing names it (however the address was typed), <c>""</c> for the root.</summary>
    private string VirtualPathOf(string physicalDirectory)
        => path.ToVirtualPath(physicalDirectory) is var virtualPath and not "." ? virtualPath : "";
}

/// <summary>What a runner query leads to.</summary>
/// <param name="Address">Where it goes.</param>
/// <param name="Path">The same as a query from the root (<c>/docs/usage</c>).</param>
/// <param name="Results">
/// What the last part matches, best first (the first is where it goes), all in one directory; where it ends with <c>..</c> or <c>.</c>, the
/// directory it goes to (as where it lists an empty directory).
/// </param>
/// <param name="More">Whether it matches more than <see cref="RunnerHandler.MaxResults"/>, which aren't listed.</param>
public sealed record RunnerAnswer(string Address, string Path, IReadOnlyList<RunnerAnswerEntry> Results, bool More);

/// <param name="Address">Its address.</param>
/// <param name="Path">Its path as a query from the root (<c>/docs/usage</c>).</param>
/// <param name="Completion">What Tab puts in the field: the path, with a trailing <c>/</c> for a directory that can be gone into.</param>
/// <param name="Name">Its name.</param>
/// <param name="ShownName">The name the listing shows (a markdown file's title, otherwise its name).</param>
/// <param name="Icon">The icon of the listing (Font Awesome classes).</param>
/// <param name="PasswordLocked">Whether a password locks it (going there asks for it).</param>
/// <param name="LeadsTo">For a redirect, its target as it is shown; null for an entry.</param>
public sealed record RunnerAnswerEntry(string Address, string Path, string Completion, string Name, string ShownName, string Icon, bool PasswordLocked,
    string? LeadsTo = null);
