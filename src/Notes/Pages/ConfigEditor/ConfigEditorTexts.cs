namespace Notes.Pages.ConfigEditor;

/// <summary>
/// The texts of the configuration page (<see cref="ConfigEditorView"/>) and its script. A site with texts of its own derives from this
/// class and registers it in place of this one, as for <see cref="Features.Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class ConfigEditorTexts
{
    public virtual string RenameDisabled => "Leave this page to rename it.";

    public virtual string WhatItIs(SettingsKind kind, bool isFile) => (kind, isFile) switch
    {
        (SettingsKind.Permissions, true) => "Permissions of this file: who may do what with it.",
        (SettingsKind.Permissions, false) => "Permissions of this directory: who may do what with it.",
        (SettingsKind.Keywords, true) => "Keywords of this file: names that Markdown files can mention it by.",
        (SettingsKind.Keywords, false) => "Keywords of this directory and of the files in it: names that Markdown files can mention them by.",
        (_, true) => "Configuration of this file: its password and options.",
        (_, false) => "Configuration of this directory: its password, options, archive and history."
    };

    public virtual string OfAFile(SettingsKind kind)
        => $"This file's entry in the {NameOf(kind)} of its folder, without the name.";

    public virtual string OfADirectory(SettingsKind kind)
        => kind == SettingsKind.Keywords ? "" : "Also applies to everything in this directory, unless set otherwise there.";
    public virtual string AdminsMayDoEverything => "Admins may always do everything.";
    public virtual string OnDisk => "On disk:";

    /// <summary>For who may open the configuration, but not save it.</summary>
    public virtual string IsReadOnly => "You may see it, but not change it.";

    /// <summary>For everyone but admins, whether something is left out or not.</summary>
    public virtual string MayLeaveOutEntries(SettingsKind kind)
        => $"Files that you can't see, or whose {NameOf(kind)} you can't open, aren't in it, and stay as they are when it is saved.";

    protected virtual string NameOf(SettingsKind kind) => kind switch
    {
        SettingsKind.Permissions => "permissions",
        SettingsKind.Keywords => "keywords",
        _ => "configuration"
    };

    // The script's

    public virtual string NothingToSave => "There is nothing to save.";
    public virtual string NotValid => "This is not valid.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save ({status}).";

    /// <summary>On the cover while it saves: turning archiving off may take long, with the archive to unzip.</summary>
    public virtual string Saving => "Saving…";
}
