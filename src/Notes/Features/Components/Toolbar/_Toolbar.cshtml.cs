using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Toolbar;

/// <summary>What the icon of a toolbar button looks like.</summary>
public enum ToolbarTone
{
    /// <summary>The usual dark icon.</summary>
    Normal,
    /// <summary>Blue: the one thing that is worth doing now (while it can be done).</summary>
    Primary,
    /// <summary>Yellow: what has to do with a password (locking it again).</summary>
    Warning,
    /// <summary>Gray: a toggle that is off.</summary>
    Secondary,
    /// <summary>Green: a toggle that is on, or the way to settings where anything is set.</summary>
    Success
}

/// <summary>What a button is about. The toolbar draws a line between buttons next to each other that are about something else.</summary>
public enum ToolbarGroup
{
    /// <summary>The way out, leftmost: to the directory above, or from a page about the entry back to it.</summary>
    Leading,
    /// <summary>Putting the entry away again: locking its password, zipping it.</summary>
    Closing,
    /// <summary>How a media file is looked at, and the way to the ones next to it.</summary>
    Viewing,
    /// <summary>The text: saving it, its views, the editor and its zoom.</summary>
    Editing,
    /// <summary>The configuration and the preferences, and what they leave out of the listing.</summary>
    Options,
    /// <summary>The changes of the entry and its earlier states.</summary>
    History,
    /// <summary>The entry as a whole: getting it out or something in, selecting it.</summary>
    Entry
}

/// <summary>
/// An icon of the toolbar, which works as a button. What the user may not do at all is left out by the page; a button that is there but can't
/// be used right now is disabled (with the reason) or shows a spinner.
/// </summary>
/// <param name="Id">Id of the element, for the scripts of the page to find it. A button without <paramref name="Href"/> does what the script
/// of the page attaches to it (<c>onClickOf</c> in site.ts).</param>
/// <param name="Group">What it is about.</param>
/// <param name="Icon">Font Awesome classes of the icon, e.g. "fa-solid fa-download".</param>
/// <param name="Label">What the button does. Shown as its tooltip, as there is no text on it.</param>
/// <param name="Key">Shortcut (see shortcuts.ts), if any.</param>
/// <param name="Href">Makes the button a link to this address.</param>
/// <param name="IsDownload">Whether the link downloads what it points at.</param>
/// <param name="Tone">Colors the icon.</param>
/// <param name="DisabledReason">Disables the button from the start, and is what its tooltip says. Scripts change it with setButtonDisabled.</param>
/// <param name="IsHidden">Hides the button from the start, for one that only belongs to a state of the page that its script shows it in.</param>
/// <param name="HasPeek">Whether the link can also be opened in a peek (peek.ts).</param>
/// <param name="CardOf">The entry (virtual path) that the link leads to, whose card it shows if that has one (reference-cards.ts).</param>
public sealed record ToolbarButton(
    string Id,
    ToolbarGroup Group,
    string Icon,
    string Label,
    string? Key = null,
    string? Href = null,
    bool IsDownload = false,
    ToolbarTone Tone = ToolbarTone.Normal,
    string? DisabledReason = null,
    bool IsHidden = false,
    bool HasPeek = false,
    string? CardOf = null);

public class _Toolbar : PageModel
{
    /// <summary>The styles of the toolbar, by their path in the library (see <see cref="Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Components/Toolbar/_Toolbar.css";

    public IReadOnlyList<ToolbarButton> Buttons { get; init; } = [];

    /// <summary>The buttons in their order, those next to each other that are of the same group together.</summary>
    public IEnumerable<IReadOnlyList<ToolbarButton>> Groups
    {
        get
        {
            List<List<ToolbarButton>> groups = [];
            foreach (ToolbarButton button in Buttons)
                if (groups.Count > 0 && groups[^1][0].Group == button.Group)
                    groups[^1].Add(button);
                else
                    groups.Add([button]);
            return groups;
        }
    }
}
