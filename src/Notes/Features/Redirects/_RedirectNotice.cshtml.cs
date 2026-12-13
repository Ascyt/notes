namespace Notes.Features.Redirects;

/// <summary>
/// Says that the page answers an address a redirect led on from (docs/preferences/redirects.md, What the browser gets): its script puts the
/// target's address into the address bar, and a message says where it was led from. Kept by the request (<see cref="Set"/>), so that the
/// error page shown for it (a 404 of the target) has it too; every layout shows it (_Overlays.cshtml).
/// </summary>
public sealed class _RedirectNotice
{
    public const string Script = "Features/Redirects/_RedirectNotice.js";

    private static readonly object Key = new();

    /// <summary>The address that was opened, as it is shown (<c>/cats</c>).</summary>
    public required string From { get; init; }

    /// <summary>The target's address, with the query, for the address bar.</summary>
    public required string Address { get; init; }

    public static void Set(HttpContext context, _RedirectNotice notice) => context.Items[Key] = notice;

    /// <summary>The notice of the request, or null if no redirect led to what it answers.</summary>
    public static _RedirectNotice? Of(HttpContext context) => context.Items[Key] as _RedirectNotice;
}
