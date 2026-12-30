namespace Notes.Pages.Shared.AppLayout;

/// <summary>
/// The texts of the layout of the app and of its parts that a site's layout may take as well (the menu, the theme button). A site with
/// texts of its own derives from this class and registers it in place of this one, as for
/// <see cref="Features.Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class LayoutTexts
{
    public virtual string Menu => "Menu";
    public virtual string About => "About";
    public virtual string Hangfire => "Hangfire";

    public virtual string Theme => "Theme";
    public virtual string LightTheme => "Light";
    public virtual string DarkTheme => "Dark";
    public virtual string MidnightTheme => "Midnight";

    public virtual string ShortcutsHint => "Holding Right Control shows additional information including keyboard shortcuts.";

    /// <summary>In place of <see cref="ShortcutsHint"/> while the shortcuts are shown.</summary>
    public virtual string ShortcutsShownHint => "Hovering over a shortcut shows it in full.";

    /// <summary>Only shown while the shortcuts are.</summary>
    public virtual string PeekHint => "Shift-clicking or long-tapping a link to an entry, or the edit, preview, permissions, configuration or preferences button, opens it in a peek over the page.";

    /// <summary>
    /// The title of a page (the browser's tab): what the page shows (an entry's name, a markdown file's title in its place, or the name of a
    /// page of the app), the directory it is in, and the title of the site, each left out where it is empty ("File • docs/notes • Notes").
    /// </summary>
    /// <param name="state">
    /// How the entry is shown, where that isn't its usual view (a directory's listing, a markdown file rendered, a file as it is now): it goes
    /// first ("Editing: File • docs/notes • Notes").
    /// </param>
    public virtual string PageTitle(string? shown, string? directory, string siteTitle, string? state = null)
    {
        string title = string.Join(" • ", new[] { shown, directory, siteTitle }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return string.IsNullOrWhiteSpace(state) ? title : $"{state}: {title}";
    }

    // The states of an entry that the title starts with (see PageTitle)
    public virtual string EditingState => "Editing";

    /// <summary>The source of a markdown file, read-only, where it may not be changed.</summary>
    public virtual string SourceState => "Source";

    /// <summary>A markdown file as Markdown for elsewhere.</summary>
    public virtual string CommonMarkState => "For other apps";
    public virtual string ConfigurationState => "Configuration";
    public virtual string PermissionsState => "Permissions";
    public virtual string KeywordsState => "Keywords";
    public virtual string PasswordState => "Locked";
    public virtual string UnzippingState => "Unzipping";
    public virtual string ZippedState => "Zipped";

    /// <summary>
    /// An earlier state of the entry: the time asked for (<c>?before=</c>) or of the commit, which the page writes in the browser's time zone
    /// (UTC, ISO 8601, until it does). With the changes of a commit, those are shown rather than the state it made.
    /// </summary>
    public virtual string EarlierState(string time, bool showsChanges) => showsChanges ? $"Changes {time}" : time;

    public virtual string LicensedUnder => "Licensed under";
    public virtual string SourceCode => "Source code";
}
