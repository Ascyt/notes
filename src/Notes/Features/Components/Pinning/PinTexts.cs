using Notes.Features.Components.Assets;

namespace Notes.Features.Components.Pinning;

/// <summary>
/// The texts of pinning the selection (<see cref="_PinButton"/>), and what the server says where it can't. A site with texts of its own derives
/// from this class and registers it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class PinTexts
{
    /// <summary>The button with the menu that asks for whom.</summary>
    public virtual string Pin => "Pin...";
    public virtual string Unpin => "Unpin...";
    public virtual string ForMe => "For me";
    public virtual string ForEveryone => "For everyone";

    /// <summary>The button in place of the menu, where there is nothing to choose.</summary>
    public virtual string PinForMe => "Pin for me";
    public virtual string UnpinForMe => "Unpin for me";

    /// <summary>The same where only pins of redirects change, which are for whoever has the redirect.</summary>
    public virtual string PinRedirects => "Pin";
    public virtual string UnpinRedirects => "Unpin";

    public virtual string Pinned => "Pinned.";
    public virtual string Unpinned => "Unpinned.";

    /// <summary>Why the button can't be used. Also the server's answer.</summary>
    public virtual string Forced => "The configuration decides whether some of the selected entries are pinned, and doesn't let it be changed here.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string Failed => "Failed ({status}).";

    // The server's

    [NotForScripts]
    public virtual string LoginRequired => "Login required to pin entries.";
    [NotForScripts]
    public virtual string NotInThisDirectory => "Only what is directly in this directory can be pinned here.";
    [NotForScripts]
    public virtual string EntryGone => "Some of the selected entries are gone. Nothing was changed.";
    [NotForScripts]
    public virtual string NoReadAccess => "No read access to some of the selected entries. Nothing was changed.";
    [NotForScripts]
    public virtual string CantChangeConfiguration => "Insufficient permissions to change the configuration of some of the selected entries. Nothing was changed.";
    [NotForScripts]
    public virtual string ConfigurationInvalid => "The configuration of some of the selected entries is not valid. It has to be fixed first. Nothing was changed.";
}
