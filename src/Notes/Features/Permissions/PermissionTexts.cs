namespace Notes.Features.Permissions;

/// <summary>
/// The texts about what the permissions do to the pages: the mark of an entry that isn't listed (<c>_UnlistedMark</c>). A site with texts of
/// its own derives from this class and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class PermissionTexts
{
    /// <summary>After the name of an entry that the listing of its directory doesn't show (it was opened by its address).</summary>
    public virtual string UnlistedMark => "Not listed in its directory";
}
