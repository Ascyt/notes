using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.HistoryViewing.Views;

/// <summary>What opens the choice of an earlier state (<see cref="_HistoryModal"/>) on the page of an entry.</summary>
public class _HistoryDialogScript : PageModel
{
    /// <summary>What is looked at ("file" or "directory"). The page knows it also where nothing is at the path any more, so it asks with it.</summary>
    public required string Kind { get; init; }
}
