using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.OwnFileChoices;

/// <summary>A box for a kind of the app's own files in an archive.</summary>
/// <param name="DisabledReason">Why it can't be ticked, or null if it can.</param>
/// <param name="Hint">What to know before ticking it.</param>
public sealed record OwnFileChoice(OwnFile File, bool IsTicked, string? DisabledReason = null, string? Hint = null)
{
    /// <summary>What is said below it. (The reason is shown, and no tooltip: a phone has none.)</summary>
    public string? Note => DisabledReason ?? Hint;
}

/// <summary>Which of the app's own files go into a download, or come in with an upload: a box for each kind (own-file-choices.ts reads them).</summary>
public class _OwnFileChoices : PageModel
{
    public const string Script = "Features/Components/OwnFileChoices/own-file-choices.js";

    /// <summary>The start of the ids, such as <c>upload</c>.</summary>
    public required string IdPrefix { get; init; }

    public required string Title { get; init; }

    public required IReadOnlyList<OwnFileChoice> Choices { get; init; }

    /// <summary>What is said below the boxes.</summary>
    public IReadOnlyList<string> Hints { get; init; } = [];

    /// <summary>Classes for the space around it.</summary>
    public string? CssClass { get; init; }

    /// <summary>Whether all of it is hidden until the script knows which kinds there are.</summary>
    public bool IsHidden { get; init; }
}
