// The dialogs of the pages (<modal>, ModalTagHelper), which aren't in the page: the server renders one when it is opened (?fragment=<name> on
// the address of the page, see Features/Fragments), and it is gone again once it is closed. The button shows a spinner meanwhile.
//
//   await openDialog('upload', { button, prepare: dialog => … })
//
// prepare is given the dialog before it is shown: a script looks up what is in it there, and attaches to it. openDialog gives the dialog once it
// is shown, or null if it couldn't be fetched (which the user was told). One that is open, or on its way, is given as it is.
//
// A dialog that needs no script opens by an attribute alone: <button data-open-dialog="kill-switch" action-label="…"><button-icon …/></button>
(function () {
    const opened = new Map<string, Promise<HTMLElement | null>>();

    function parseDialog(html: string): HTMLElement {
        const template = document.createElement('template');
        template.innerHTML = html;
        const dialog = template.content.querySelector<HTMLElement>('.modal');
        if (!dialog)
            throw new Error('No dialog in the answer');
        return document.adoptNode(dialog);
    }

    async function fetchDialog(name: string, query: Record<string, string>): Promise<HTMLElement> {
        // (A page that opens it at once has it with it, instead of fetching it: the password dialog of a locked entry's page)
        const inPage = document.querySelector<HTMLTemplateElement>(`template[data-dialog="${name}"]`)?.content.querySelector<HTMLElement>('.modal');
        if (inPage)
            return document.importNode(inPage, true);
        // (Through window.fetch, so that a password it needs is asked for, _PasswordModal.ts)
        const response = await fetch(window.location.pathname + '?' + new URLSearchParams({ fragment: name, ...query }));
        if (!response.ok)
            throw new Error(String(response.status));
        return parseDialog(await response.text());
    }

    // Where no button shows that it is being fetched (a file dropped into an editor): a card at the bottom
    function showLoading(): () => void {
        const card = document.createElement('div');
        card.className = 'floating-card card shadow dialog-loading';
        const body = document.createElement('div');
        body.className = 'card-body d-flex align-items-center gap-2 py-2 px-3 text-secondary';
        const spinner = document.createElement('span');
        spinner.className = 'spinner-border spinner-border-sm';
        spinner.setAttribute('aria-hidden', 'true');
        body.append(spinner, textsOf('dialog-texts').loading);
        card.append(body);
        document.getElementById('floating-cards')?.append(card);
        return () => card.remove();
    }

    async function open(name: string, { button, query = {}, html, prepare }: OpenDialogOptions): Promise<HTMLElement | null> {
        let dialog: HTMLElement;
        const hideLoading = button || html !== undefined ? null : showLoading();
        if (button)
            setButtonBusy(button, true);
        try {
            dialog = html === undefined ? await fetchDialog(name, query) : parseDialog(html);
        } catch {
            opened.delete(name);
            notify(textsOf('dialog-texts').loadFailed, 'danger');
            return null;
        } finally {
            hideLoading?.();
            if (button)
                setButtonBusy(button, false);
        }

        // (First, so that what the script does once it is closed may open it again)
        dialog.addEventListener('hidden.bs.modal', function () {
            opened.delete(name);
            bootstrap.Modal.getInstance(dialog)?.dispose();
            dialog.remove();
        });
        document.body.append(dialog);
        htmx.process(dialog);
        htmx.trigger(dialog, 'htmx:load');
        prepare?.(dialog);
        bootstrap.Modal.getOrCreateInstance(dialog).show();
        return dialog;
    }

    window.openDialog = function (name, options = {}) {
        let dialog = opened.get(name);
        if (!dialog) {
            dialog = open(name, options);
            opened.set(name, dialog);
        }
        return dialog;
    };

    document.addEventListener('click', async function (e) {
        const button = e.target instanceof Element ? e.target.closest<HTMLElement>('[data-open-dialog]') : null;
        if (!button)
            return;
        const dialog = await openDialog(button.dataset.openDialog!, { button });
        // Closed, the focus is where it was
        dialog?.addEventListener('hidden.bs.modal', () => button.focus());
    });
})();
