using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Editor.InsertMedia;

/// <summary>What puts files into a markdown file, on the page of its editor. Its dialog is <see cref="_InsertMediaModal"/>.</summary>
public class _InsertMedia : PageModel
{
    /// <summary>The styles and the script of the dialog, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Editor/InsertMedia/_InsertMedia.css";
    public const string Script = "Features/Editor/InsertMedia/_InsertMedia.js";
}
