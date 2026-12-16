using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Fragments;

namespace Notes.Features.Preview;

/// <summary>The dialog that shows another page. Has nothing to show but is its own model, like every partial: the page is the browser's to load.</summary>
public class _PreviewModal : PageModel
{
    /// <summary>The styles and the script, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Preview/_Preview.css";
    public const string Script = "Features/Preview/preview.js";
}

/// <summary><c>?fragment=preview</c>, for anyone: what the page in it shows is decided by that page.</summary>
public sealed class PreviewDialog : IAppFragment
{
    public string Name => "preview";

    public FragmentView? ViewFor(HttpContext context) => new("/Features/Preview/_PreviewModal.cshtml", new _PreviewModal());
}
