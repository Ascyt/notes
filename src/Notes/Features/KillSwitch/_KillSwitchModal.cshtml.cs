using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Fragments;

namespace Notes.Features.KillSwitch;

/// <summary>The confirmation of the kill switch. Has nothing to show but is its own model, like every partial.</summary>
public class _KillSwitchModal : PageModel;

/// <summary><c>?fragment=kill-switch</c>, for admins.</summary>
public sealed class KillSwitchDialog : IAppFragment
{
    public string Name => "kill-switch";

    public FragmentView? ViewFor(HttpContext context)
        => context.User.IsInRole(AppAccess.AdminRole)
            ? new FragmentView("/Features/KillSwitch/_KillSwitchModal.cshtml", new _KillSwitchModal())
            : null;
}
