using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Create;

/// <summary>
/// What an address creates as soon as its page is open: <c>?new-directory</c> and <c>?new-file</c> (docs/development/url-parameters.md, Creating by
/// an address). The server creates nothing for them: the script of this component sends the same request as the buttons do (<see cref="CreateHandler"/>).
/// </summary>
public class _CreateByAddress : PageModel
{
    /// <summary>The script, by its path in the library (see <see cref="Assets.ComponentAssets"/>).</summary>
    public const string Script = "Features/Components/Create/_CreateByAddress.js";

    public const string NewDirectoryParameter = "new-directory";
    public const string NewFileParameter = "new-file";

    /// <summary>Whether the address asks for something to be created, so that the page needs this component.</summary>
    public static bool IsAskedFor(IQueryCollection query) => query.ContainsKey(NewDirectoryParameter) || query.ContainsKey(NewFileParameter);
}
