namespace Notes.Features.Peek;

/// <summary>
/// The texts of the peek (<see cref="_PeekModal"/>). A site with texts of its own derives from this class and registers it in place of this
/// one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class PeekTexts
{
    public virtual string Peek => "Peek";
    public virtual string Loading => "Loading the page…";
    public virtual string Close => "Close";

    /// <summary>Leads to the page itself, in place of the one behind the peek.</summary>
    public virtual string FullScreen => "Full screen";

    /// <summary>Asked when the peek is closed with changes that would be lost.</summary>
    public virtual string LeaveUnsaved => "There are unsaved changes in the peek, which will be lost. Close it?";
}
