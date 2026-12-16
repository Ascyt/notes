using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Components.Upload;

/// <summary>The dialog of an upload. Has nothing to show but is its own model, like every partial: which files there are only the browser knows.</summary>
public class _UploadModal : PageModel;

/// <summary><c>?fragment=upload</c>, of a directory the user may add to.</summary>
public sealed class UploadDialog(AccessTree tree) : IEntryFragment
{
    public string Name => "upload";

    public FragmentView? ViewFor(EntryRequest request)
        => Directory.Exists(request.PhysicalPath) && tree.CreateDeniedReason(request.User, request.PhysicalPath) is null
            ? new FragmentView("/Features/Components/Upload/_UploadModal.cshtml", new _UploadModal())
            : null;
}
