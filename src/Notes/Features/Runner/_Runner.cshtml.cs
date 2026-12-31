using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Runner;

/// <summary>
/// The runner: a field at the top left of the page (Space opens it) that goes to an entry in or below the current directory, or anywhere a path
/// leads (<c>..</c>, a leading <c>/</c>), by a part of each name. Where a query leads is asked of the server (<see cref="RunnerHandler"/>).
/// Only on the page of an entry as it is now: the earlier states have nothing to go to by name.
/// </summary>
public class _Runner : PageModel
{
    /// <summary>The styles and the script of the runner, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Runner/_Runner.css";
    public const string Script = "Features/Runner/_Runner.js";
}
