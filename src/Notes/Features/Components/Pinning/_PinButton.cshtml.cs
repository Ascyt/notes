using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Pinning;

/// <summary>The button of the selection's card that pins or unpins, which the script makes what the <see cref="PinOffer"/> says.</summary>
public class _PinButton : PageModel
{
    /// <summary>The script, by its path in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Script = "Features/Components/Pinning/_PinButton.js";
}
