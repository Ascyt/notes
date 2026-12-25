using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Fragments;
using Notes.Features.Operations.Switching;

namespace Notes.Features.KillSwitch;

/// <summary>The confirmation of the kill switch, and the switch for the storage operations alone.</summary>
public class _KillSwitchModal : PageModel
{
    /// <summary>See <see cref="StorageOperationsSwitch"/>.</summary>
    public required bool AreStorageOperationsOn { get; init; }
}

/// <summary><c>?fragment=kill-switch</c>, for admins.</summary>
public sealed class KillSwitchDialog(StorageOperationsSwitch storageSwitch) : IAppFragment
{
    public string Name => "kill-switch";

    public FragmentView? ViewFor(HttpContext context)
        => context.User.IsInRole(AppAccess.AdminRole)
            ? new FragmentView("/Features/KillSwitch/_KillSwitchModal.cshtml", new _KillSwitchModal { AreStorageOperationsOn = storageSwitch.IsOn })
            : null;
}
