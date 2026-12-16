using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Fragments;

namespace Notes.Features.Passwords;

/// <summary>
/// The dialog that asks for the password of a locked entry. Its script is on every page (part of the layout's overlays): whenever the server answers
/// a request of the page's scripts with <see cref="PasswordGate.RequiredHeader"/>, it asks, unlocks the entry and sends the request again, so
/// nothing that was being done (an edit that wasn't saved yet) is lost.
/// </summary>
public class _PasswordModal : PageModel
{
    /// <summary>The styles and the script of the dialog, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Passwords/_PasswordModal.css";
    public const string Script = "Features/Passwords/_PasswordModal.js";
}

/// <summary><c>?fragment=password</c>, for anyone: it is the same whatever it is asked for, so it tells nothing (the script says which entry).</summary>
public sealed class PasswordDialog : IAppFragment
{
    public string Name => "password";

    public FragmentView? ViewFor(HttpContext context)
        => new("/Features/Passwords/_PasswordModal.cshtml", new _PasswordModal());
}
