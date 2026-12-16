namespace Notes.Features.Components.Modal;

/// <summary>
/// The texts of opening a dialog, which is fetched then (dialogs.ts). A site with texts of its own derives from this class and registers it in
/// place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class DialogTexts
{
    /// <summary>While it is fetched, where no button shows that it is.</summary>
    public virtual string Loading => "Loading…";

    public virtual string LoadFailed => "This couldn't be loaded. Check the connection and try again.";
}
