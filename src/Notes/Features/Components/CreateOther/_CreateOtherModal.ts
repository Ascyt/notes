// "Create other..." below the listing, and its dialog (_CreateOtherModal.cshtml): the choice of what to create, then the fields of that. Both are
// in the dialog from the start, so choosing loads nothing. What was typed stays when going back to the choice.
(function () {
    onClickOf('create-other-button', async function () {
        const button = document.getElementById('create-other-button')!;
        const dialog = await openDialog('create-other', { button, prepare: bind });
        dialog?.addEventListener('hidden.bs.modal', () => button.focus());
    });

    function bind(dialog: HTMLElement): void {
        const texts = textsOf('create-other-texts');
        const title = dialog.querySelector<HTMLElement>('.modal-title')!;
        const choice = dialog.querySelector<HTMLElement>('[data-choice]')!;
        const forms = [...dialog.querySelectorAll<HTMLFormElement>('form[data-create]')];
        const problemBox = dialog.querySelector<HTMLElement>('[data-problem]')!;
        const backButton = dialog.querySelector<HTMLButtonElement>('[data-back]')!;
        const createButton = dialog.querySelector<HTMLButtonElement>('[data-submit]')!;
        const token = dialog.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        let isCreating = false;

        /** Shows the fields of what was chosen, or the choice again. */
        function show(chosen: HTMLFormElement | null): void {
            choice.hidden = chosen !== null;
            for (const form of forms)
                form.hidden = form !== chosen;
            backButton.hidden = createButton.hidden = chosen === null;
            title.textContent = chosen?.dataset.title ?? texts.createOther;
            showProblem(null);
            if (chosen === null)
                return;
            // (The button is outside of the forms, and is that of the one that shows: so Enter in a field uses it)
            createButton.setAttribute('form', chosen.id);
            const field = chosen.querySelector('input')!;
            field.focus();
            field.select();
        }

        function showProblem(problem: string | null): void {
            problemBox.textContent = problem;
            problemBox.hidden = problem === null;
        }

        /** What is wrong, or null once it is created: the page is left then. */
        async function create(what: string, fields: object): Promise<string | null> {
            try {
                const response = await fetch(location.pathname + '?create=' + what, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token, 'Content-Type': 'application/json' },
                    body: JSON.stringify(fields)
                });
                // A new directory is answered with a redirect to it, which counts whatever is answered there (it may not be readable)
                if (response.redirected)
                    location.assign(response.url);
                else if (response.ok)
                    location.reload();
                else
                    return await response.text() || fillIn(texts.createFailed, { status: response.status });
                return null;
            } catch {
                return fillIn(texts.createFailed, { status: 'network error' });
            }
        }

        const valueOf = (form: HTMLFormElement, name: string) => (form.elements.namedItem(name) as HTMLInputElement).value.trim();

        async function submit(form: HTMLFormElement): Promise<void> {
            if (isCreating)
                return;
            isCreating = true;
            setButtonBusy(createButton, true);
            showProblem(null);
            const isRedirect = form.dataset.create === 'redirect';
            const shortName = isRedirect ? valueOf(form, 'shortName') : '';
            const problem = await create(form.dataset.create!, isRedirect
                ? { shortName, to: valueOf(form, 'to'), onlyForMe: (form.elements.namedItem('onlyForMe') as HTMLInputElement).checked }
                : { fieldsFrom: valueOf(form, 'fieldsFrom') });
            if (problem === null) {
                // (Busy until the next page is there)
                if (isRedirect)
                    notifyAfterNavigation(fillIn(texts.redirectCreated, { name: shortName }), 'success');
                return;
            }
            isCreating = false;
            setButtonBusy(createButton, false);
            showProblem(problem);
        }

        for (const button of dialog.querySelectorAll<HTMLButtonElement>('[data-choose]'))
            button.addEventListener('click', function () {
                if (button.getAttribute('aria-disabled') !== 'true')
                    show(forms.find(form => form.dataset.create === button.dataset.choose)!);
            });
        for (const form of forms)
            form.addEventListener('submit', function (e) {
                e.preventDefault();
                void submit(form);
            });
        backButton.addEventListener('click', function () {
            const chosen = forms.find(form => !form.hidden);
            show(null);
            dialog.querySelector<HTMLElement>(`[data-choose="${chosen?.dataset.create}"]`)?.focus();
        });
    }
})();
