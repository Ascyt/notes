namespace Notes.Features.Preview;

/// <summary>
/// The texts of the preview (<see cref="_PreviewModal"/>). A site with texts of its own derives from this class and registers it in place of this
/// one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class PreviewTexts
{
    public virtual string Preview => "Preview";
    public virtual string Loading => "Loading the page…";
    public virtual string Close => "Close";

    /// <summary>Leads to the page itself, in place of the one behind the preview.</summary>
    public virtual string FullScreen => "Full screen";

    /// <summary>Asked when the preview is closed with changes that would be lost.</summary>
    public virtual string LeaveUnsaved => "There are unsaved changes in the preview, which will be lost. Close it?";
}
