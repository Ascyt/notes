using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Fragments;

namespace Notes.Features.Components.Upload;

/// <summary>
/// The dialog that offers to continue an upload. Has nothing to show but is its own model, like every partial: what is to be continued only the
/// browser knows.
/// </summary>
public class _UploadResumeModal : PageModel;

/// <summary><c>?fragment=upload-resume</c>, for whoever is logged in, who are the only ones who upload.</summary>
public sealed class UploadResumeDialog : IAppFragment
{
    public string Name => "upload-resume";

    public FragmentView? ViewFor(HttpContext context)
        => context.User.Identity?.IsAuthenticated == true
            ? new FragmentView("/Features/Components/Upload/_UploadResumeModal.cshtml", new _UploadResumeModal())
            : null;
}
