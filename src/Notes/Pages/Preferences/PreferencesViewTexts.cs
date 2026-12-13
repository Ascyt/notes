namespace Notes.Pages.Preferences;

/// <summary>
/// The texts of the preferences of an entry (<see cref="PreferencesView"/>) and its script. A site with texts of its own derives from this
/// class and registers it in place of this one, as for <see cref="Features.Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class PreferencesViewTexts
{
    public virtual string RenameDisabled => "Leave the preferences to rename it.";

    public virtual string PreferencesOf(bool isFile) => isFile ? "Preferences of this file." : "Preferences of this directory.";

    /// <summary>For a directory: which options are about it alone.</summary>
    public virtual string OfADirectory
        => "displayName and pinned are for this directory itself; every other option for it and everything in it.";

    public virtual string OwnTitle => "What you set for this path";
    public virtual string AppliesTitle => "What applies";
    public virtual string UserLayer => "Your preferences";
    public virtual string LocalLayer => "This browser";
    public virtual string OnlyLocal => "Not logged in: only the preferences of this browser, which the server never sees.";
    public virtual string ViewLegend => "View legend";
    public virtual string LegendTitle => "Where a value comes from";
    public virtual string Close => "Close";

    // The legend: how the layers are walked, then each layer, from the one that comes first
    public virtual string LegendIntro
        => "Each option is looked for in these layers, from the top down. The first layer that sets it decides, and the layers below it don't "
           + "count. The color of a value under \"What applies\" says which layer that is; hovering the value says it too.";
    public virtual string LegendPaths
        => "In every layer but the address, a value set for a directory counts for everything in it as well, unless something set closer to "
           + "the entry sets it otherwise: the closest one decides. \"inherit\": false in a block stops this for that layer, so that what is "
           + "set above it doesn't count there. displayName and pinned only count for the entry they are set for.";
    public virtual string LegendAutomatic
        => "null means automatic: it decides like any other value, but leaves the value to the app, which infers it where it can and takes "
           + "the default where it can't. So null in your preferences takes away a value the configuration gives.";

    public virtual string LegendForced
        => "Set in forcedOptions of the configuration of this directory, of one above it, or of the file's entry. Nobody can set it "
           + "otherwise: not the address, not this browser, not your preferences.";
    public virtual string LegendAddress
        => "Given in the address of this page, such as ?theme=dark. It counts for that one page and is gone when you leave it.";
    public virtual string LegendLocal
        => "Saved in this browser only, and never sent to the server: only the options the page applies itself (theme, editor, zoom, "
           + "autoSave, downloadArchive) can be saved here. The switch above the left editor edits them.";
    public virtual string LegendUser
        => "Saved on the server with your account, so it is the same on every device you log in on. Only for those logged in.";
    public virtual string LegendOptions
        => "Set in options of the configuration of this directory, of one above it, or of the file's entry: what applies to everyone who "
           + "doesn't set it otherwise.";
    public virtual string LegendInferred
        => "Left to the app, which can tell it by itself: the system's theme, the simple editor on a phone, the title of a Markdown file as "
           + "its display name.";
    public virtual string LegendDefault => "Left to the app, and nothing can be inferred: the option's own default.";

    /// <summary>The answer to a save without logging in, which the page doesn't offer.</summary>
    public virtual string NotLoggedIn => "Log in to save preferences on the server; without logging in, they are kept in this browser.";

    // The script's

    public virtual string NothingToSave => "There is nothing to save.";
    public virtual string NotValid => "The preferences are not valid.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save ({status}).";

    public virtual string SavedLocally => "Saved in this browser.";
    public virtual string Saved => "Saved.";
    public virtual string DiscardChanges => "Discard the changes that aren't saved?";

    /// <summary>The comment at the top of what applies.</summary>
    public virtual string AppliesComment => "Every option, with the value that applies here. Hover a value to see where it comes from.";

    /// <summary>For everyone but admins, after what <c>redirects</c> is, whether there are any that aren't listed or not.</summary>
    public virtual string UnlistedRedirectsLeftOut => "Those of the configuration that aren't listed are shown to admins only.";

    public virtual string SourceForced => "Forced configuration";
    public virtual string SourceAddress => "Address parameter";
    public virtual string SourceLocal => "Saved in this browser";
    public virtual string SourceUser => "Your preferences";
    public virtual string SourceOptions => "Configuration";
    public virtual string SourceInferred => "Inferred from environment";
    public virtual string SourceDefault => "Default";

    /// <summary>Before what an option does, in the comment above it, where nothing applies it yet.</summary>
    public virtual string NotImplementedYet => "(Not implemented yet)";

    /// <summary>After the layer of a value that is left to the app.</summary>
    public virtual string Automatic => "(automatic)";

    /// <summary>After an inferred value, where a layer set it to automatic ({source}: that layer).</summary>
    public virtual string SetToAutomaticBy => "(set to automatic by: {source})";

    /// <summary>For admins, after the layer of a value of the configuration: which one ({path}).</summary>
    public virtual string InConfigurationOf => "of {path}";

    // What is wrong with local preferences, which the script checks itself ({where}: the option)
    public virtual string LocalNotJson => "Not valid JSON: {error}";
    public virtual string LocalNotAnObject => "The preferences must be an object.";
    public virtual string LocalNotHere => "{where}: can't be set in the browser, only on the server.";
    public virtual string LocalNotAValue => "{where}: must be {values}.";
}
