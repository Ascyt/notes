using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Operations;

/// <summary>
/// What follows the storage operations that run now, on every page of who is logged in: the button in the navbar, which is there while there are
/// any and opens their list (<see cref="_OperationsModal"/>), and the toasts.
/// </summary>
public class _Operations : PageModel
{
    public const string Script = "Features/Operations/_Operations.js";
}
