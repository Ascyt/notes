// The account page (Account.cshtml): resetting what this browser keeps for itself. The editor of the preferences is the configuration page's
// script (ConfigEditorView.ts).
(function () {
    const texts = textsOf('config-editor-texts');

    onClickOf('reset-local-button', function () {
        if (!window.confirm(texts.resetLocalConfirm))
            return;
        // What the pages saved by themselves (the theme, the zoom, …) too. Drafts and uploads that are under way are kept
        try {
            localPreferences.clear();
        } catch {
        }
        // Loaded again, so that the theme and the zoom are those without them
        notifyAfterNavigation(texts.localWasReset, 'success');
        window.location.reload();
    });
})();
