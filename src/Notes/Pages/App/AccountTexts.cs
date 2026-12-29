namespace Notes.Pages.App;

/// <summary>
/// The texts of the account page (<see cref="AccountModel"/>) and its scripts. A site with texts of its own derives from this class and
/// registers it in place of this one, as for <see cref="Features.Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class AccountTexts
{
    public virtual string Account => "Account";
    public virtual string Preferences => "Your preferences";

    public virtual string EnablePreferences => "Enable preferences";

    public virtual string EnablePreferencesHint
        => "Switched off, everything is shown as if no preferences were set, neither here nor in the browser, except for the theme. "
            + "What is set is kept.";

    /// <summary>In place of <see cref="EnablePreferencesHint"/>. Also the server's answer.</summary>
    public virtual string CantSwitchWhileInvalid => "This can be switched once the saved preferences are valid again.";

    public virtual string EditPreferences => "Edit preferences...";

    /// <summary>Above the editor of all preferences.</summary>
    public virtual string PreferencesHint
        => "Your profile, and your options for every path, saved on the server for wherever you log in. The sliders button of an entry "
            + "(P) shows what applies to it.";

    public virtual string LocalPreferences => "Saved in this browser";

    public virtual string LocalPreferencesHint
        => "Preferences saved in this browser only, including the theme, editor, zoom and download options last chosen on a page.";

    public virtual string ResetLocal => "Reset the preferences saved in this browser";
    public virtual string LogOut => "Log out";

    // The scripts' (the editor's are those of the configuration page, by the same names)

    public virtual string NothingToSave => "There is nothing to save.";
    public virtual string NotValid => "The preferences are not valid.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save ({status}).";

    public virtual string PreferencesWereEnabled => "Preferences are enabled.";
    public virtual string PreferencesWereDisabled => "Preferences are disabled.";
    public virtual string ResetLocalConfirm => "Reset all preferences saved in this browser, including the theme, editor, zoom and download options?";
    public virtual string LocalWasReset => "The preferences saved in this browser were reset.";
}
