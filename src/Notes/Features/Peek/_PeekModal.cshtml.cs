using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Fragments;

namespace Notes.Features.Peek;

/// <summary>The dialog that shows another page. Has nothing to show but is its own model, like every partial: the page is the browser's to load.</summary>
public class _PeekModal : PageModel
{
    /// <summary>The styles and the script, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Peek/_Peek.css";
    public const string Script = "Features/Peek/peek.js";
}

/// <summary><c>?fragment=peek</c>, for anyone: what the page in it shows is decided by that page.</summary>
public sealed class PeekDialog : IAppFragment
{
    public string Name => "peek";

    public FragmentView? ViewFor(HttpContext context) => new("/Features/Peek/_PeekModal.cshtml", new _PeekModal());
}
