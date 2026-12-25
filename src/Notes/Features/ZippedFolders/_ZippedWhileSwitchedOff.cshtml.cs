using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// The page of an entry in an archived folder that is zipped while storage operations are switched off
/// (<see cref="Operations.Switching.StorageOperationsSwitch"/>): it isn't unzipped then (<see cref="ArchiveGate"/>).
/// </summary>
public class _ZippedWhileSwitchedOff : PageModel
{
    /// <summary>The virtual path of the archived folder, as the user sees it.</summary>
    public string Display { get; init; } = "";
}
