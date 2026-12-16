using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Fragments;

namespace Notes.Features.Live.Tabs;

/// <summary>The dialog of the open tabs: an admin's lists every user's, anyone else's their own.</summary>
public class _OpenTabsModal : PageModel
{
    /// <summary>The users with their tabs, the viewer first.</summary>
    public required IReadOnlyList<TabsOfUser> Users { get; init; }

    /// <summary>Whether the viewer is an admin.</summary>
    public required bool IsAdmin { get; init; }
}

/// <summary><c>?fragment=open-tabs</c>, for whoever is logged in.</summary>
public sealed class OpenTabsDialog(OpenTabsForPages openTabs) : IAppFragment
{
    public const string FragmentName = "open-tabs";

    public string Name => FragmentName;

    public FragmentView? ViewFor(HttpContext context)
        => context.User.Identity?.IsAuthenticated == true
            ? new FragmentView("/Features/Live/Tabs/_OpenTabsModal.cshtml", new _OpenTabsModal
            {
                Users = openTabs.VisibleTo(context.User),
                IsAdmin = context.User.IsInRole(AppAccess.AdminRole)
            })
            : null;
}
