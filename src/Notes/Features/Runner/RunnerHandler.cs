using System.Text;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Bridges;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Cards;
using Notes.Features.Redirects;
using Notes.Pages.Browse;

namespace Notes.Features.Runner;

/// <summary>
/// Answers where a runner query leads from the entry (<c>GET /docs?runner=us/view</c>): from the directory, or from the folder of the file. The
/// answer is HTML (<see cref="_RunnerResults"/>): what the last part matches, best first, as links, which the page lists under the field while
/// it is typed; or 404 if it leads nowhere. The first is where the query leads. The page goes there itself. See <see cref="RunnerResolver"/> for how a query is followed.
/// </summary>
public sealed class RunnerHandler(RunnerResolver resolver, EntryLocations locations, IPathService path, LimitsConfig limits,
    Listing.ListingArranger arranger, EntryCards cards, FragmentAnswers answers) : IEntryGetAction
{
    public const string RunnerParameter = "runner";

    /// <summary>At most this many matches are listed: a short query in a large directory matches most of it, with every key typed.</summary>
    public const int MaxResults = 100;

    public string Parameter => RunnerParameter;

    /// <summary>What may be seen of each directory on the way is checked there.</summary>
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> GetAsync(EntryRequest request)
    {
        string query = request.Value.Trim();
        // A query is a path of names, at most; anything longer can't lead anywhere a path could
        if (query.Length == 0 || Encoding.UTF8.GetByteCount(query) > limits.MaxPathBytes)
            return new BadRequestResult();

        string startDirectory = Directory.Exists(request.PhysicalPath) ? request.PhysicalPath : locations.ParentOf(request.PhysicalPath)!;
        RunnerResult result = await resolver.ResolveAsync(request.User, VirtualPathOf(startDirectory), query);
        if (result.Redirect is { } redirect)
            return AnswerOf(request, [ResultOf(request, redirect)], result.Matches);
        if (result.VirtualPath is not { } found)
            return new NotFoundResult();

        // Ending with .. or . (or listing an empty directory) nothing is matched: the directory it goes to is the one result
        RunnerResultEntry[] itself = result.Matches.Count == 0
            ? [new RunnerResultEntry(AddressOf(found), PathOf(found), CompletionOf(found, canGoInto: true), NameOf(found), NameOf(found),
                EntryIcons.Directory, PasswordLocked: false, HasCard: cards.HasCardAt(request.User, found))]
            : [];
        return AnswerOf(request, itself, result.Matches);
    }

    /// <summary>What comes before the matches (a redirect, the directory itself), and as many of them as are listed.</summary>
    private IActionResult AnswerOf(EntryRequest request, RunnerResultEntry[] first, IReadOnlyList<RunnerCandidate> matches)
        => answers.Of(request.Context, new FragmentView("/Features/Runner/_RunnerResults.cshtml", new _RunnerResults
        {
            Results = [.. first, .. matches.Take(MaxResults).Select(match => ResultOf(request, match))],
            HasMore = matches.Count > MaxResults
        }));

    /// <summary>
    /// The redirect whose short name the last part is, which comes before what it matches. Tab completes to its target, if that is a directory that
    /// can be gone into.
    /// </summary>
    private RunnerResultEntry ResultOf(EntryRequest request, RedirectLink redirect)
    {
        string path = PathOf(redirect.ShortNamePath);
        string completion = redirect.VirtualPath is { } target && resolver.CanGoInto(request.User, target) ? CompletionOf(target, canGoInto: true) : path;
        return new RunnerResultEntry(redirect.Href, path, completion, redirect.ShortName, redirect.ShownName, redirect.Icon, PasswordLocked: false,
            HasCard: redirect.VirtualPath is { } leadsTo && cards.HasCardAt(request.User, leadsTo), LeadsTo: redirect.Target);
    }

    private RunnerResultEntry ResultOf(EntryRequest request, RunnerCandidate match)
        => new(LinkOf(request, match), PathOf(match.VirtualPath), CompletionOf(match.VirtualPath, match.CanGoInto), match.Name, match.ShownName,
            match.Icon, match.PasswordLocked, HasCard: !match.PasswordLocked && path.ToPhysicalPath(match.VirtualPath) is { } physicalPath
                && cards.HasCard(request.User, physicalPath, match.IsDirectory));

    /// <summary>The address of a match as the listing links it: a Markdown file to its editor where <c>openMarkdownIn</c> says so.</summary>
    private string LinkOf(EntryRequest request, RunnerCandidate match)
        => !match.IsDirectory && !match.PasswordLocked && path.ToPhysicalPath(match.VirtualPath) is { } physicalPath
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
