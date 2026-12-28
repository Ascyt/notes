using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Lists.Changes;

namespace Notes.Pages.ListDefinitionEditor;

/// <summary>
/// The dialog that asks whether the items of a list should follow the definition that is about to be saved, and says what that changes
/// (<c>POST ?definitionChanges</c>, <see cref="DefinitionChangesHandler"/>).
/// </summary>
public class _DefinitionChangesModal : PageModel
{
    public required ItemsSurvey Survey { get; init; }

    /// <summary>The other lists with these fields (virtual paths) that the user may open, and which of them are zipped.</summary>
    public required IReadOnlyList<(string VirtualPath, bool IsZipped)> OtherLists { get; init; }

    /// <summary>The version of the definition that is saved now, which the changes are worked out from.</summary>
    public required uint Version { get; init; }

    /// <summary>Why the items can't be changed now, or null: the definition can only be saved without them then.</summary>
    public required string? WhyNotNow { get; init; }

    /// <summary>Whether it could be that a field was only renamed, without the definition saying so.</summary>
    public bool MayLackFormerName => Survey is { Added.Count: > 0 } && Survey.Removed.Any(removed => removed.WithValue > 0);
}
