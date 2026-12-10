namespace Notes.Pages.App;

/// <summary>
/// The texts of the account page (<see cref="AccountModel"/>) and its scripts. A site with texts of its own derives from this class and
/// registers it in place of this one, as for <see cref="Features.Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class AccountTexts
{
    public virtual string Account => "Account";
    public virtual string Preferences => "Your preferences";

    public virtual string PreferencesHint
        => "Your profile, and your options for every path, saved on the server for wherever you log in. The sliders button of an entry "
            + "(P) shows what applies to it.";

    public virtual string LocalPreferences => "This browser";

    public virtual string LocalPreferencesHint
        => "What this browser keeps for itself: its own preferences, and the theme, editor, zoom and download choices the pages remember.";

    public virtual string ResetLocal => "Reset the preferences of this browser";
    public virtual string LogOut => "Log out";

    // The scripts' (the editor's are those of the configuration page, by the same names)

    public virtual string NothingToSave => "There is nothing to save.";
    public virtual string NotValid => "The preferences are not valid.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save ({status}).";

    public virtual string ResetLocalConfirm => "Forget the preferences of this browser, and the choices its pages remember?";
    public virtual string LocalWasReset => "The preferences of this browser were reset.";
}
