// The account page (Account.cshtml): resetting what this browser keeps for itself. The editor of the preferences is the configuration page's
// script (ConfigEditorView.ts).
(function () {
    const texts = textsOf('config-editor-texts');

    // The browser's own preferences (PreferencesView.ts), and the choices the pages remember: the theme (theme.ts), the zoom (editor.ts), the
    // editor and auto-save (FileView.ts), the download dialog (_ArchiveModal.ts). Drafts and uploads that are under way are kept.
    const LOCAL_KEYS = ['notes.preferences', 'theme', 'notes.editorZoom', 'notes.simpleEditor', 'notes.autoSave', 'notes.archive-options'];

    onClickOf('reset-local-button', function () {
        if (!window.confirm(texts.resetLocalConfirm))
            return;
        try {
            for (const key of LOCAL_KEYS)
                localStorage.removeItem(key);
        } catch {
        }
        // Loaded again, so that the theme and the zoom are those without them
        notifyAfterNavigation(texts.localWasReset, 'success');
        window.location.reload();
    });
})();
