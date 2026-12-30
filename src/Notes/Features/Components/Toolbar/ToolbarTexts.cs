namespace Notes.Features.Components.Toolbar;

/// <summary>
/// The texts of the buttons of the toolbar (<see cref="ToolbarButtons"/>): what each one does, shown as its tooltip and read out. A site with
/// texts of its own derives from this class, overrides what it says differently and registers its class in place of this one
/// (docs/library.md): <c>builder.Services.AddSingleton&lt;ToolbarTexts, SiteToolbarTexts&gt;()</c>.
/// </summary>
public class ToolbarTexts
{
    public virtual string Up => "Go to the directory above";

    /// <summary>Why <see cref="Up"/> is disabled in the topmost directory.</summary>
    public virtual string NothingAbove => "There is no directory above this one.";

    public virtual string Save => "Save";
    public virtual string AutoSave => "Auto-save";

    /// <summary>Why Save is disabled while there are no changes.</summary>
    public virtual string NothingToSave => "There is nothing to save.";

    public virtual string Edit => "Edit this file";
    public virtual string ViewSource => "View the source of this file";
    public virtual string Preview => "Preview this file";

    public virtual string Information(bool isFile) => isFile ? "About this file" : "About this directory";
    public virtual string CommonMark => "Show as Markdown for other apps";
    public virtual string CopyAll => "Copy all of it";

    /// <summary>The editor's script (FileView.ts) changes it to the label of the view it leads to.</summary>
    public virtual string SimpleView => "Switch to the simple editor (for phones)";

    public virtual string Indent => "Indent";
    public virtual string Outdent => "Outdent";
    public virtual string FoldAll => "Fold or unfold all";
    public virtual string InsertMedia => "Insert an image or another file";
    public virtual string ZoomIn => "Zoom in";
    public virtual string ZoomOut => "Zoom out";
    public virtual string PreviousMedia => "Previous media file";
    public virtual string NextMedia => "Next media file";
    public virtual string NoPreviousMedia => "This is the first media file of the directory.";
    public virtual string NoNextMedia => "This is the last media file of the directory.";
    public virtual string Fullscreen => "Fullscreen";
    public virtual string Raw => "View the raw file";
    public virtual string SaveAsPdf => "Save as PDF (print)";

    public virtual string Download(bool isFile)
        => isFile ? "Download this file" : "Download this directory as a zip";

    public virtual string DownloadAsArchive => "Download this directory as an archive";
    public virtual string LockEntry(bool isFile) => isFile ? "Lock this file again (its password)" : "Lock this directory again (its password)";

    public virtual string ZipEntry(bool encrypted)
        => encrypted ? "Zip and encrypt this directory now" : "Zip this directory now";

    public virtual string Upload => "Upload files or a directory";

    public virtual string EditConfiguration(bool isFile)
        => isFile ? "Edit the configuration of this file" : "Edit the configuration of this directory";

    /// <summary>For who may not change it.</summary>
    public virtual string ViewConfiguration(bool isFile)
        => isFile ? "View the configuration of this file" : "View the configuration of this directory";

    /// <param name="canChange">False for who may only see them.</param>
    public virtual string Keywords(bool isFile, bool canChange)
        => (canChange ? "Edit" : "View") + (isFile ? " the keywords of this file" : " the keywords of this directory");

    public virtual string EditPermissions(bool isFile)
        => isFile ? "Edit the permissions of this file" : "Edit the permissions of this directory";

    public virtual string History => "View an earlier state";
    public virtual string Commits => "Show the changes";
    public virtual string ShowChangesOfCommit => "Show what this commit changed";
    public virtual string ShowStateOfCommit => "Show the state of this commit";
    public virtual string ResetConfiguration => "Reset to the default configuration (only saved with Save)";
    public virtual string ResetPermissions => "Reset to the default permissions (only saved with Save)";
    public virtual string ResetKeywords => "Remove all keywords and what is set about them (only saved with Save)";
    public virtual string MakeList => "Make this directory a list";
    public virtual string EditListDefinition => "Edit the definition of this list";

    /// <summary>For who may not change it.</summary>
    public virtual string ViewListDefinition => "View the definition of this list";

    public virtual string ResetListDefinition => "Reset to an empty definition (only saved with Save)";
    public virtual string DeleteListDefinition => "Delete the definition";
    public virtual string Preferences => "Preferences";
    public virtual string ResetPreferences => "Reset to nothing set (only saved with Save)";
    public virtual string ResetAccountPreferences => "Reset to empty preferences (only saved with Save)";

    public virtual string ShowUnlisted(bool shown) => shown ? "Hide the entries that aren't listed" : "Show the entries that aren't listed";

    /// <summary>The box of an open file in the toolbar (selection-toggle.ts changes it to the other one).</summary>
    public virtual string SelectFile => "Select this file";

    public virtual string UnselectFile => "Unselect this file";

    /// <summary>The same for the directory whose listing it is above (_SelectionBar.ts).</summary>
    public virtual string SelectDirectory => "Select this directory";

    public virtual string UnselectDirectory => "Unselect this directory";

    /// <summary>With a dash in the box: only something inside the directory is selected.</summary>
    public virtual string UnselectInside => "Unselect everything in this directory";

    public virtual string RootNotSelectable => "The root can't be selected.";

    /// <summary>Where the server couldn't be asked, or said nothing about why.</summary>
    public virtual string SelectionNotChanged => "The selection couldn't be changed.";

    public virtual string BackToEntry(bool isFile)
        => isFile ? "Back to this file" : "Back to this directory";
    public virtual string BackToAccount => "Back to the account page";
}
