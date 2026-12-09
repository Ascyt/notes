using System.Text;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Bridges;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;

namespace Notes.Features.Runner;

/// <summary>
/// Answers where a runner query leads from the entry (<c>GET /docs?runner=us/view</c>): from the directory, or from the folder of the file. The
/// answer is the address to go to, as JSON (<c>{"address": "/docs/usage/viewing-and-editing.md"}</c>), or 404 if it leads nowhere; the page
/// goes there itself. See <see cref="RunnerResolver"/> for how a query is followed.
/// </summary>
public sealed class RunnerHandler(RunnerResolver resolver, EntryLocations locations, IPathService path, LimitsConfig limits) : IEntryGetAction
{
    public const string RunnerParameter = "runner";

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
        return Task.FromResult<IActionResult>(result.VirtualPath is { } found
            ? new JsonResult(new { address = VirtualPaths.ToAddress(found == "" ? "." : found) })
            : new NotFoundResult());
    }

    /// <summary>The virtual path of the directory as the listing names it (however the address was typed), <c>""</c> for the root.</summary>
    private string VirtualPathOf(string physicalDirectory)
        => path.ToVirtualPath(physicalDirectory) is var virtualPath and not "." ? virtualPath : "";
}
