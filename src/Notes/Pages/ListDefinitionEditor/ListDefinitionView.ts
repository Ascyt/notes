// Deleting the definition of a list, on the page that edits it (ListDefinitionView.cshtml), whose editor is that of the configuration
// (ConfigEditorView.ts).
(function () {
    const texts = textsOf('config-editor-texts');
    const deleteButton = document.getElementById('delete-definition-button')!;

    async function deleteDefinition(): Promise<void> {
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        setButtonBusy(deleteButton, true);
        let response: Response | undefined;
        try {
            response = await fetch('?listdef', { method: 'DELETE', headers: { 'RequestVerificationToken': token } });
        } catch {
            // the server wasn't reached
        }
        setButtonBusy(deleteButton, false);
        if (!response?.ok) {
            const message = await response?.text();
            notify(message || fillIn(texts.deleteFailed, { status: response?.status ?? 'network error' }), 'danger');
            return;
        }
        // What isn't saved goes with it, so the browser doesn't ask about that
        document.dispatchEvent(new Event('config-editor-discard'));
        notifyAfterNavigation(texts.deleted, 'success');
        window.location.href = window.location.pathname;
    }

    onClickOf('delete-definition-button', async function () {
        await openDialog('delete-list-definition', {
            button: deleteButton,
            prepare: dialog => dialog.querySelector('#delete-definition-confirm')!.addEventListener('click', function () {
                bootstrap.Modal.getOrCreateInstance(dialog).hide();
                void deleteDefinition();
            })
        });
    });

    // Once it is saved, there is one to delete
    document.addEventListener('config-editor-saved', () => setButtonDisabled(deleteButton, null));
})();
