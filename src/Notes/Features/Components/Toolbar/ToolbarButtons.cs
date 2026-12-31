namespace Notes.Features.Components.Toolbar;

/// <summary>
/// The buttons the pages use, so that the same button looks and behaves the same everywhere, with what they say from <see cref="ToolbarTexts"/>.
/// </summary>
public sealed class ToolbarButtons(ToolbarTexts texts)
{
    /// <summary>What leads to settings is green where anything is set (docs/usage/organizing.md, The settings of an entry).</summary>
    private static ToolbarTone ToneOfSettings(bool isInUse) => isInUse ? ToolbarTone.Success : ToolbarTone.Normal;

    /// <summary>
    /// To the directory above the entry, leftmost; disabled where the breadcrumb starts. It has the keys of the breadcrumb's link there
    /// (<see cref="Breadcrumb._Breadcrumb.HasUpButton"/>).
    /// </summary>
    public ToolbarButton Up(Breadcrumb._Breadcrumb breadcrumb)
    {
        string? disabledReason = breadcrumb.ParentVirtualPath is not { } parent ? texts.NothingAbove
            // (In an earlier state: one that is gone has no page now either)
            : breadcrumb.ParentsWithoutHistory.GetValueOrDefault(parent) is { ExistsNow: false } gone ? gone.Reason
            : null;
        return new(Id: "up-button", Group: ToolbarGroup.Leading, Icon: "fa-solid fa-arrow-up", Label: texts.Up, Key: "!ArrowUp Backspace",
            Href: disabledReason is null ? Helpers.VirtualPaths.ToAddress(breadcrumb.ParentVirtualPath!) : null, HasPeek: true, DisabledReason: disabledReason,
            CardOf: breadcrumb.ShowsCards && disabledReason is null ? breadcrumb.ParentVirtualPath : null);
    }

    /// <param name="disabledReason">Why the file can never be saved here; without one it can be whenever there are changes.</param>
    public ToolbarButton Save(string? disabledReason = null)
        => new(Id: "save-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-floppy-disk",
            Label: texts.Save, Key: "^s", Tone: ToolbarTone.Primary,
            DisabledReason: disabledReason ?? texts.NothingToSave);

    /// <summary>
    /// Auto-save on or off (FileView.ts keeps the choice in the browser, and colours it while it is on): the file is then edited live, every
    /// change saved as it is made, and Save is hidden.
    /// </summary>
    public ToolbarButton AutoSave()
        => new(Id: "autosave-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-arrows-spin", Label: texts.AutoSave, Key: "^!s");

    /// <summary>From the rendered markdown to its editor.</summary>
    public ToolbarButton Edit()
        => new(Id: "edit-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-pencil", Label: texts.Edit, Key: "e", Href: "?edit",
            HasPeek: true);

    /// <summary>
    /// In place of <see cref="Edit"/> where the file can't be changed: from the rendered markdown to its source, in the read-only editor.
    /// </summary>
    public ToolbarButton ViewSource()
        => new(Id: "view-source-button", Group: ToolbarGroup.Editing, Icon: "fa-regular fa-file-code",
            Label: texts.ViewSource, Key: "e", Href: "?edit", HasPeek: true);

    /// <summary>
    /// From the editor of a markdown file to what it looks like rendered. Same key as <see cref="Edit"/>, so that it goes back and forth.
    /// </summary>
    /// <param name="cardOf">The file (virtual path), whose card shows it as it is saved, or null for none.</param>
    public ToolbarButton Preview(string? cardOf = null)
        => new(Id: "preview-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-book", Label: texts.Preview, Key: "e", Href: "?",
            HasPeek: true, CardOf: cardOf);

    /// <summary>From a markdown file, or its editor, to the file as Markdown for elsewhere (docs/usage/commonmark.md).</summary>
    public ToolbarButton CommonMark()
        => new(Id: "commonmark-button", Group: ToolbarGroup.Editing, Icon: "fa-brands fa-markdown", Label: texts.CommonMark, Key: "m",
            Href: "?" + Markdown.CommonMark.MarkdownTranslation.Parameter, HasPeek: true);

    /// <summary>Puts all of the text of the editor on the clipboard (FileView.ts).</summary>
    public ToolbarButton CopyAll()
        => new(Id: "copy-all-button", Group: ToolbarGroup.Editing, Icon: "fa-regular fa-copy", Label: texts.CopyAll, Key: "!c",
            Tone: ToolbarTone.Primary);

    /// <summary>
    /// Uploads an image, video or any other file and writes a link to it into the markdown file where the cursor is (_InsertMedia).
    /// </summary>
    /// <param name="disabledReason">Why nothing can be added next to the file, as a hint (another path given in the dialog may still work).</param>
    public ToolbarButton InsertMedia(string? disabledReason = null)
        => new(Id: "insert-media-button", Group: ToolbarGroup.Editing, Icon: "fa-regular fa-image",
            Label: texts.InsertMedia, Key: "!i", DisabledReason: disabledReason);
    
    /// <summary>
    /// Indents the lines of the selection, or inserts an indent at the cursor: what Tab does in the code editor, for the simple view, where
    /// a phone has no Tab key. The page's script shows the two only in the simple view (in the code editor, Ctrl+] and Ctrl+[ are Monaco's own).
    /// </summary>
    public ToolbarButton Indent()
        => new(Id: "indent-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-indent", Label: texts.Indent, Key: "^]", IsHidden: true);

    /// <summary>Takes an indent away from the lines of the selection, or the line of the cursor: what Shift+Tab does in the code editor.</summary>
    public ToolbarButton Outdent()
        => new(Id: "outdent-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-outdent", Label: texts.Outdent, Key: "^[", IsHidden: true);

    /// <summary>
    /// Between the code editor (Monaco) and the simple view, only the text, which works better on a phone. The page's script sets the
    /// icon and label to those of the view it leads to, and keeps the choice.
    /// </summary>
    public ToolbarButton SimpleView()
        => new(Id: "simple-view-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-mobile-screen-button", Label: texts.SimpleView, Key: "!+E");
    
    /// <summary>Folds everything in the code editor, or unfolds it. The page's script shows it only there.</summary>
    public ToolbarButton FoldAll()
        => new(Id: "fold-all-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-down-left-and-up-right-to-center", Label: texts.FoldAll, Key: "!.",
            IsHidden: true);

    /// <summary>
    /// Makes the text of the editor larger (see editorZoom in editor.ts, which keeps the zoom). Plus is typed with Shift on some layouts.
    /// </summary>
    public ToolbarButton ZoomIn()
        => new(Id: "zoom-in-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-magnifying-glass-plus", Label: texts.ZoomIn, Key: "!=");

    /// <summary>Makes the text of the editor smaller.</summary>
    public ToolbarButton ZoomOut()
        => new(Id: "zoom-out-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-magnifying-glass-minus", Label: texts.ZoomOut, Key: "!-");

    /// <summary>
    /// From a media file to the one before it in the grid of its directory, disabled at the first. The arrow keys are left to a video or audio
    /// player that has the focus (see shortcuts.ts), which seeks with them.
    /// </summary>
    /// <param name="href">The address of the media before it, or null if it is the first.</param>
    public ToolbarButton PreviousMedia(string? href)
        => new(Id: "previous-media-button", Group: ToolbarGroup.Viewing, Icon: "fa-solid fa-chevron-left",
            Label: texts.PreviousMedia, Key: "ArrowLeft", Href: href, HasPeek: true,
            DisabledReason: href is null ? texts.NoPreviousMedia : null);

    /// <summary>From a media file to the one after it in the grid of its directory, disabled at the last.</summary>
    /// <param name="href">The address of the media after it, or null if it is the last.</param>
    public ToolbarButton NextMedia(string? href)
        => new(Id: "next-media-button", Group: ToolbarGroup.Viewing, Icon: "fa-solid fa-chevron-right",
            Label: texts.NextMedia, Key: "ArrowRight", Href: href, HasPeek: true,
            DisabledReason: href is null ? texts.NoNextMedia : null);

    /// <summary>Shows an image, video or PDF over the whole screen (BinaryView), and leaves it again.</summary>
    public ToolbarButton Fullscreen()
        => new(Id: "fullscreen-button", Group: ToolbarGroup.Viewing, Icon: "fa-solid fa-expand", Label: texts.Fullscreen, Key: "f");

    /// <summary>
    /// The bytes of a media file as the browser shows them, instead of the page around them. Every file has them (<c>?raw</c>), but only on
    /// media does the browser show more than the page already does.
    /// </summary>
    public ToolbarButton Raw()
        => new(Id: "raw-button", Group: ToolbarGroup.Entry, Icon: "fa-regular fa-file-code", Label: texts.Raw, Key: "^u", Href: "?raw");

    /// <summary>
    /// Saves the rendered markdown as a PDF, through the browser's print dialog (markdown-print.ts). Ctrl+P, which prints anyway, goes
    /// through it too, so that the PDF always looks the same.
    /// </summary>
    public ToolbarButton SaveAsPdf()
        => new(Id: "pdf-button", Group: ToolbarGroup.Entry, Icon: "fa-solid fa-file-pdf", Label: texts.SaveAsPdf, Key: "^p");

    public ToolbarButton Download(bool isFile)
        => new(Id: "download-button", Group: ToolbarGroup.Entry, Icon: "fa-solid fa-download",
            Label: texts.Download(isFile), Key: "!PageDown", Href: "?download",
            IsDownload: true);

    /// <summary>
    /// In place of <see cref="Download"/> for a directory as it is now, for a logged-in user: opens the dialog that asks how to make the archive
    /// (_ArchiveModal).
    /// </summary>
    public ToolbarButton DownloadAsArchive()
        => new(Id: "download-button", Group: ToolbarGroup.Entry, Icon: "fa-solid fa-download", Label: texts.DownloadAsArchive, Key: "!PageDown");

    /// <summary>Opens the dialog that asks for files or a directory to upload (_UploadModal).</summary>
    public ToolbarButton Upload(string? disabledReason = null)
        => new(Id: "upload-button", Group: ToolbarGroup.Entry, Icon: "fa-solid fa-upload",
            Label: texts.Upload, Key: "!PageUp", DisabledReason: disabledReason);

    /// <summary>
    /// The way to the page of the permissions, left of that to the configuration. Only for admins, and not there at all for anyone else (unlike
    /// the other buttons, which are disabled with a reason): nobody else is to know that such a page exists.
    /// </summary>
    /// <param name="isFile">Whether the permissions are of a file (otherwise of a directory).</param>
    /// <param name="isInUse">Whether anything is set there (as for all settings, see <see cref="EntrySettings.SettingsInUse"/>).</param>
    public ToolbarButton Permissions(bool isFile, bool isInUse)
        => new(Id: "perms-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-user-shield",
            Label: texts.EditPermissions(isFile), Key: "+C", Href: "?perms", HasPeek: true, Tone: ToneOfSettings(isInUse));

    /// <summary>
    /// The way to the configuration page. Only for those who may open the configuration, and like <see cref="Permissions"/> not there at all for
    /// anyone else.
    /// </summary>
    /// <param name="isFile">Whether the configuration is of a file (otherwise of a directory).</param>
    /// <param name="canChange">Whether the user may also change it.</param>
    public ToolbarButton Config(bool isFile, bool isInUse, bool canChange)
        => new(Id: "config-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-gear",
            Label: canChange ? texts.EditConfiguration(isFile) : texts.ViewConfiguration(isFile), Key: "c", Href: "?config", HasPeek: true,
            Tone: ToneOfSettings(isInUse));

    /// <summary>
    /// Opens the keywords of the entry (_KeywordsModal.ts). Only for those who may see how they are set, and like <see cref="Permissions"/> not
    /// there at all for anyone else.
    /// </summary>
    public ToolbarButton Keywords(bool isFile, bool isInUse, bool canChange)
        => new(Id: "keywords-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-hashtag", Label: texts.Keywords(isFile, canChange), Key: "k",
            Tone: ToneOfSettings(isInUse));

    /// <summary>
    /// The way to the definition that makes a directory a list (docs/administration/lists.md): for everyone where there is one, otherwise only for
    /// those who may make one.
    /// </summary>
    public ToolbarButton ListDefinition(bool isList, bool canChange)
        => new(Id: "list-definition-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-clipboard-list",
            Label: !isList ? texts.MakeList : canChange ? texts.EditListDefinition : texts.ViewListDefinition, Key: "l", Href: "?listdef", HasPeek: true,
            Tone: ToneOfSettings(isList));

    /// <summary>
    /// The way to the preferences of the entry (docs/preferences/editing.md), for everyone: what they set for it and what applies. Not in earlier
    /// states, which have no options.
    /// </summary>
    /// <param name="isInUse">Whether the user set any for the entry in their account. Those in the browser are added by preferences-button.ts.</param>
    public ToolbarButton Preferences(bool isInUse)
        => new(Id: "preferences-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-sliders",
            Label: texts.Preferences, Key: "p", Href: "?preferences", HasPeek: true, Tone: ToneOfSettings(isInUse));

    /// <summary>Opens what there is to know about the entry (information.ts). Not in earlier states, which have no times and sizes of their own.</summary>
    public ToolbarButton Information(bool isFile)
        => new(Id: "information-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-info", Label: texts.Information(isFile), Key: "F1");

    /// <summary>Puts <c>{}</c> into the editor of the preferences of an entry (it is only saved by Save).</summary>
    public ToolbarButton ResetPreferences()
        => new(Id: "reset-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-rotate-left", Label: texts.ResetPreferences, Key: "^!r");

    /// <summary>Puts preferences that set nothing into the editor of all preferences (it is only saved by Save).</summary>
    public ToolbarButton ResetAccountPreferences()
        => new(Id: "reset-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-rotate-left", Label: texts.ResetAccountPreferences, Key: "^!r");

    /// <summary>
    /// Opens the choice of an earlier state to look at (_HistoryModal). Only for those who may see the history of the entry, and for admins,
    /// who see it disabled where the configuration leaves the entry out of the history: for everyone else there are no earlier states.
    /// </summary>
    /// <param name="disabledReason">Why there are no earlier states to see (only for admins, who may know about the configuration).</param>
    public ToolbarButton History(string? disabledReason = null)
        => new(Id: "history-button", Group: ToolbarGroup.History, Icon: "fa-solid fa-calendar",
            Label: texts.History, Key: "!H", DisabledReason: disabledReason);

    /// <summary>
    /// Shows or hides the list of the changes of the entry (_CommitSidebar), its shortcut also focuses it; in the view of a commit, where the list
    /// is always shown, it focuses it or leaves it. It is there wherever the history button is (left of it), and disabled for the same reason.
    /// </summary>
    public ToolbarButton Commits(string? disabledReason = null)
        => new(Id: "commits-button", Group: ToolbarGroup.History, Icon: "fa-brands fa-git-alt",
            Label: texts.Commits, Key: "h", DisabledReason: disabledReason);

    /// <summary>
    /// In the view of a commit, the way between its state and what it changed of the entry (docs/development/history-specification.md, "The
    /// changes of a commit"), right of the changes button.
    /// </summary>
    /// <param name="href">The address of the other view, with the commit in it (so the card's script leaves it as it is).</param>
    /// <param name="leadsToChanges">Whether it leads from the state to the changes, or back.</param>
    /// <param name="disabledReason">Why the other view can't be shown, if it can't.</param>
    public ToolbarButton CommitChanges(string href, bool leadsToChanges, string? disabledReason = null)
        => leadsToChanges
            ? new(Id: "commit-changes-button", Group: ToolbarGroup.History, Icon: "fa-solid fa-code-compare",
            Label: texts.ShowChangesOfCommit, Key: "+H", Href: href,
                DisabledReason: disabledReason)
            : new(Id: "commit-changes-button", Group: ToolbarGroup.History, Icon: "fa-solid fa-code-commit",
            Label: texts.ShowStateOfCommit, Key: "+H", Href: href,
                DisabledReason: disabledReason);

    /// <summary>
    /// Locks the entry's own password, which is unlocked now (and what is unlocked inside it), and goes to the folder it is in (POST
    /// ?lock=entry, _PasswordModal.ts). Only where the entry has a password of its own that is unlocked.
    /// </summary>
    public ToolbarButton LockEntry(bool isFile)
        => new(Id: "lock-entry-button", Group: ToolbarGroup.Closing, Icon: "fa-solid fa-lock",
            Label: texts.LockEntry(isFile), Tone: ToolbarTone.Warning);

    /// <summary>
    /// Zips the directory, an archived folder that is unzipped now, and goes to the folder it is in (POST ?zip=entry, _Unzipping.ts). Only
    /// there.
    /// </summary>
    public ToolbarButton ZipEntry(bool encrypted)
        => new(Id: "zip-entry-button", Group: ToolbarGroup.Closing, Icon: encrypted ? "fa-solid fa-shield" : "fa-solid fa-file-zipper",
            Label: texts.ZipEntry(encrypted),
            Tone: encrypted ? ToolbarTone.Warning : ToolbarTone.Primary);

    /// <summary>
    /// Shows the entries of the directory that aren't listed for the user too, marked, or hides them again (<c>?showUnlisted</c>). Only for
    /// admins, and only where there are such entries: green while they are shown.
    /// </summary>
    /// <param name="shown">Whether they are shown now, so that it leads to the listing without them.</param>
    public ToolbarButton ShowUnlisted(bool shown)
        => new(Id: "show-unlisted-button", Group: ToolbarGroup.Options, Icon: "fa-solid fa-link-slash", Label: texts.ShowUnlisted(shown), Key: "!+U",
            Href: shown ? "?" : "?showUnlisted", Tone: shown ? ToolbarTone.Success : ToolbarTone.Secondary);

    /// <summary>
    /// The box of the page's file or directory, rightmost: selects it or unselects it, as its box in the listing does (selection-toggle.ts; with
    /// a listing, _SelectionBar.ts), which also changes the icon, label and color: the link color while selected, as the boxes of the listing.
    /// Only for those who may select, and not in an earlier state.
    /// </summary>
    /// <param name="selected">Whether it is selected now.</param>
    /// <param name="isRoot">Whether it is the root, which can't be selected.</param>
    public ToolbarButton SelectEntry(bool isFile, bool selected, bool isRoot = false)
        => new(Id: "select-entry-button", Group: ToolbarGroup.Entry, Icon: selected ? "fa-solid fa-square-check" : "fa-regular fa-square",
            Label: (isFile, selected) switch
            {
                (true, false) => texts.SelectFile,
                (true, true) => texts.UnselectFile,
                (false, false) => texts.SelectDirectory,
                (false, true) => texts.UnselectDirectory
            },
            Key: "x", Tone: selected ? ToolbarTone.Primary : ToolbarTone.Normal, DisabledReason: isRoot ? texts.RootNotSelectable : null);

    /// <summary>Puts the default configuration into the editor of the configuration page (it is only saved by Save).</summary>
    public ToolbarButton ResetConfig()
        => new(Id: "reset-button", Group: ToolbarGroup.Editing, Icon: "fa-solid fa-rotate-left", Label: texts.ResetConfiguration, Key: "^!r");

    /// <summary>The same on the page of the permissions.</summary>
    public ToolbarButton ResetPermissions()
        => ResetConfig() with { Label = texts.ResetPermissions };

    /// <summary>The same on the page of the keywords.</summary>
    public ToolbarButton ResetKeywords()
        => ResetConfig() with { Label = texts.ResetKeywords };

    /// <summary>The same on the page of a list's definition.</summary>
    public ToolbarButton ResetListDefinition()
        => ResetConfig() with { Label = texts.ResetListDefinition };

    /// <summary>Asks whether to delete the definition of a list (ListDefinitionView.ts).</summary>
    /// <param name="disabledReason">Why it can't be: there is none.</param>
    public ToolbarButton DeleteListDefinition(string? disabledReason = null)
        => new(Id: "delete-definition-button", Group: ToolbarGroup.Editing, Icon: "fa-regular fa-trash-can", Label: texts.DeleteListDefinition,
            Key: "Delete", DisabledReason: disabledReason);

    /// <summary>From a page about the entry (its configuration, its preferences) back to the entry itself, leftmost like <see cref="Up"/>.</summary>
    public ToolbarButton BackToEntry(bool isFile, string virtualPath)
        => new(Id: "back-button", Group: ToolbarGroup.Leading, Icon: "fa-solid fa-arrow-left",
            Label: texts.BackToEntry(isFile), Key: "Backspace", Href: Helpers.VirtualPaths.ToAddress(virtualPath), CardOf: virtualPath);

    /// <summary>From the editor of all preferences back to the account page, like <see cref="BackToEntry"/>.</summary>
    public ToolbarButton BackToAccount(string href)
        => new(Id: "back-button", Group: ToolbarGroup.Leading, Icon: "fa-solid fa-arrow-left",
            Label: texts.BackToAccount, Key: "Backspace", Href: href);
}
