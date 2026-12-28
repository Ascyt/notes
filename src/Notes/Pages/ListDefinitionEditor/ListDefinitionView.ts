// What the page that edits the definition of a list (ListDefinitionView.cshtml) adds to the editor of the configuration (ConfigEditorView.ts):
// asking before it is saved whether the items should follow what changed, keeping the names that fields had (field-names.ts), and deleting it.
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

    // ---- Saving it, with the items or without them

    let formerNames: FormerNames | undefined;
    document.addEventListener('config-editor-ready', () => { formerNames = keepFormerNames(window.editor!); });

    /** Asks in the dialog: how to save it, or null if it isn't to be saved. */
    async function askAboutItems(html: string): Promise<HowToSave | null> {
        return await new Promise(function (resolve) {
            let answer: HowToSave | null = null;
            void openDialog('definition-changes', {
                html,
                prepare: function (dialog) {
                    // (If someone else saves another one meanwhile, this is about nothing that is there any more)
                    const headers = { 'X-Notes-Version': dialog.querySelector<HTMLElement>('[data-version]')!.dataset.version! };
                    const close = () => bootstrap.Modal.getOrCreateInstance(dialog).hide();
                    dialog.querySelector('#save-without-items')!.addEventListener('click', function () {
                        answer = { headers };
                        close();
                    });
                    dialog.querySelector('#save-with-items')!.addEventListener('click', function () {
                        const deleted = [...dialog.querySelectorAll<HTMLInputElement>('[data-delete-values]:checked')]
                            .map(toggle => toggle.dataset.deleteValues!);
                        answer = {
                            headers,
                            query: { items: 'change', ...(deleted.length > 0 ? { deleteValues: deleted.join(',') } : {}) },
                            isOperation: true
                        };
                        close();
                    });
                    dialog.addEventListener('hidden.bs.modal', () => resolve(answer));
                }
            }).then(dialog => {
                if (!dialog)
                    resolve(null); // (which the user was told)
            });
        });
    }

    configEditor.beforeSaving = async function () {
        formerNames?.apply();
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        const response = await fetch('?definitionChanges', {
            method: 'POST',
            headers: { 'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8' },
            body: window.editor!.getValue()
        });
        if (!response.ok)
            return { refusal: response };
        // (204: no item would change)
        return response.status === 204 ? {} : await askAboutItems(await response.text());
    };

    document.addEventListener('config-editor-saved', function () {
        formerNames?.track();
        // There is one to delete now
        setButtonDisabled(deleteButton, null);
    });
})();
