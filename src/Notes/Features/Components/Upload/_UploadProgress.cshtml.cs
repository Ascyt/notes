using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Upload;

/// <summary>What a dialog that sends files shows while it does: a spinner with what it is at, and how far it got (<c>_UploadProgress.cshtml</c>).</summary>
public class _UploadProgress : PageModel
{
    /// <summary>What the ids of the parts start with: <c>{IdPrefix}-progress</c> (the whole), <c>-status</c>, <c>-bar</c> and <c>-detail</c>.</summary>
    public required string IdPrefix { get; init; }

    /// <summary>The classes of the whole (its margins).</summary>
    public string CssClass { get; init; } = "";

    /// <summary>Whether there is a line for the detail under the bar (what is being sent, how fast).</summary>
    public bool ShowsDetail { get; init; }
}
