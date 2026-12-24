namespace Notes.Features.Editor;

/// <summary>
/// The texts of the editors: the page of a file (<see cref="Pages.Editor.FileView"/>, with its binary view), the code editor that it shares
/// with the configuration page and the changes of a commit, and what their scripts say. A site with texts of its own derives from this class
/// and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>. The scripts' texts are properties, with
/// what changes in braces.
/// </summary>
public class EditorTexts
{
    /// <summary>The simple editor, read out.</summary>
    public virtual string FileContents => "File contents";

    public virtual string FileIsEmpty => "This file is empty.";

    public virtual string TooLarge(string size, string maxTextSize)
        => $"This file is too large ({size}) to be shown here (text is shown up to {maxTextSize}). It may be downloaded using the download button above.";

    public virtual string Binary(string size)
        => $"This file is binary ({size}) and cannot be viewed here. It may be downloaded using the download button above.";

    // The server's, when a file is saved

    public virtual string CantChange => "Insufficient permissions to change this file.";
    public virtual string TooLongToSave(string maxSize) => $"The text is too long to be saved (at most {maxSize}).";
    public virtual string NotUtf8 => "The text isn't valid UTF-8. Nothing was saved.";
    public virtual string GoneWhileSaving => "The file was renamed, moved or deleted in the meantime. Nothing was saved.";
    // Auto-save, as the tooltip of its button says it is

    public virtual string AutoSaveOn => "Auto-save is on: every change is saved as it is made";
    public virtual string AutoSaveConnecting => "Auto-save is on: connecting…";
    public virtual string AutoSaveSaving => "Auto-save is on: saving…";
    public virtual string AutoSaveOffline => "Auto-save is on, but there is no connection: what you change is saved once there is one";
    public virtual string AutoSaveOff => "Auto-save is off";

    /// <summary>A page can't edit the file live (it may not change it, it is gone, or it is no text that can be edited).</summary>
    public virtual string LiveCantEdit => "This file can't be edited with auto-save right now. Load the page again.";

    /// <summary>A save made on another version of the file than it is at now (the page's toast, which stays).</summary>
    public virtual string ChangedMeanwhile => "Unable to save as that would overwrite changes made in another tab or by another user.";

    /// <summary>The link of that toast: the page as the file is now, with auto-save on, in a new tab.</summary>
    public virtual string OpenCurrentState => "Open current state in new tab";

    /// <summary>The page restored changes that weren't saved when it was last left (kept in the browser).</summary>
    public virtual string DraftRestored => "Unsaved changes from earlier were restored.";

    /// <summary>The button of that toast: the page as the file is now, without them.</summary>
    public virtual string DiscardDraft => "Discard";

    /// <summary>The file edited live was changed outside the app, which wins (the page's toast as it takes the file anew).</summary>
    public virtual string ChangedOutside => "The file was changed outside the app: it is shown as it is now.";

    // Others who edit the file live: the card, and what a page without auto-save is told when they start ({names})
    public virtual string AlsoEditing => "Also editing:";
    public virtual string OthersEditing => "Also editing this file live: {names}. Saving would overwrite their changes; turn on auto-save to edit together.";

    public virtual string InUse => "The file is in use and couldn't be replaced. Nothing was saved.";

    // The scripts'

    public virtual string Copied => "Copied.";
    public virtual string NotCopied => "The browser didn't allow copying. The text is selected: copy it with Ctrl+C.";

    /// <summary>In a peek opened from the editor, on the page of the file as Markdown for elsewhere, where the server says nothing about why.</summary>
    public virtual string UnsavedNotTranslated => "The unsaved changes could not be shown: this is the file as it was saved last.";

    public virtual string NothingToSave => "There is nothing to save.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string SaveFailed => "Failed to save file ({status}).";

    public virtual string UnsavedBeforeRenaming => "The file has unsaved changes, which have to be saved before renaming.";
    public virtual string ZoomedInFully => "The editor is zoomed in as far as it goes.";
    public virtual string ZoomedOutFully => "The editor is zoomed out as far as it goes.";
    public virtual string CodeEditorIndents => "The code editor indents with Tab.";
    public virtual string SwitchToCodeEditor => "Switch to the code editor";
    public virtual string SwitchToSimpleEditor => "Switch to the simple editor (for phones)";

    /// <summary>The field of Ctrl+G in the code editor (editor-go-to-line.ts), read out, and what it shows while it is empty.</summary>
    public virtual string GoToLine => "Go to line";

    public virtual string GoToLineHint => "Line, line:column, +lines or -lines";

    /// <summary>Why the fullscreen button of a file that isn't text is disabled.</summary>
    public virtual string CantBeShown => "The file can't be shown.";

    public virtual string NoFullscreen => "Fullscreen isn't supported in this browser.";
}
