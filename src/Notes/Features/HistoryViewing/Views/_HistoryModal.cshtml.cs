using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.HistoryViewing.Views;

/// <summary>The choice of an earlier state of the current file or directory, behind the History button of the toolbar.</summary>
public class _HistoryModal : PageModel
{
    /// <summary>The styles and the script of the choice of a time, by their paths in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/HistoryViewing/Views/_HistoryModal.css";
    public const string Script = "Features/HistoryViewing/Views/_HistoryModal.js";

    /// <summary>What <c>?fragment=</c> calls it.</summary>
    public const string FragmentName = "history";

    /// <summary>Whether a file is looked at (otherwise a directory), for the texts.</summary>
    public required bool IsFile { get; init; }

    /// <summary>The times at which the entry can be seen as it was, the latest first; null where there is no history yet.</summary>
    public required IReadOnlyList<States.VisibleTimeRange>? VisibleTimes { get; init; }
}
