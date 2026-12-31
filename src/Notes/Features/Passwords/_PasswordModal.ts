// Passwords of entries (_PasswordModal.cshtml): whatever the page's scripts ask the server for, an answer that says a password is needed
// (the header X-Notes-Password-Required, with the address of the entry that has it) opens the dialog, unlocks that entry
// (POST <address>?unlock, with the password in the body, never in an address) and sends the request again, so nothing that was being
// done is lost (an edit that wasn't saved yet). Cancelling hands the script the answer as it was, which it shows as an error like any other.
//
//   passwordPrompt.ask('/docs/secret')   asks for the password of that entry; resolves to whether it was unlocked
//
// Too many wrong passwords make the next one wait (Retry-After): the dialog counts down meanwhile. On the page of a locked entry
// (#password-prompt) the dialog opens by itself, and the page is loaded again once it is unlocked.
//
// While anything is unlocked (#lock-button is shown), using the page keeps it unlocked (POST ?unlock=renew, at most once a minute), and the
// lock button locks everything again at once.
(function () {
    const REQUIRED_HEADER = 'X-Notes-Password-Required';
    const RENEW_EVERY_MS = 60 * 1000;

    // The parts of the dialog while it is open (bind)
    let modal: HTMLElement;
    let input: HTMLInputElement;
    let toggle: HTMLElement;
    let error: HTMLElement;
    let confirmButton: HTMLElement;
    const texts = textsOf('password-texts');
    const originalFetch = window.fetch.bind(window);

    const token = () => document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;

    // ---- The dialog

    let current: { address: string; resolve: (unlocked: boolean) => void } | null = null; // what the dialog is open for
    let waiting: Promise<boolean> | null = null;      // a request for the same entry while the dialog is open shares its answer
    let countdown: number | null = null;    // the timer while the next password has to wait
    let waitUntil = 0;                      // when that is over, also for the dialog that is opened meanwhile

    function showError(message: string): void {
        error.textContent = message || '';
        error.hidden = !message;
    }

    function waitThen(seconds: number): void {
        clearInterval(countdown ?? undefined);
        let left = seconds;
        waitUntil = Date.now() + seconds * 1000;
        const tick = function () {
            if (left <= 0) {
                clearInterval(countdown ?? undefined);
                countdown = null;
                showError('');
                setButtonDisabled(confirmButton, null);
                return;
            }
            const message = fillIn(texts.wait, { seconds: left });
            showError(message);
            setButtonDisabled(confirmButton, message);
            left--;
        };
        tick();
        countdown = window.setInterval(tick, 1000);
    }

    function retryAfterOf(response: Response): number | null {
        const seconds = parseInt(response.headers.get('Retry-After') || '', 10);
        return Number.isFinite(seconds) && seconds > 0 ? seconds : null;
    }

    function nameOf(address: string): string {
        return decodeURIComponent(address).replace(/^\/+/, '') || '/';
    }

    // Resolves to whether the entry at the address was unlocked
    function ask(address: string): Promise<boolean> {
        if (current !== null)
            return current.address === address ? waiting! : Promise.resolve(false);

        waiting = new Promise<boolean>(function (resolve) {
            current = { address, resolve };
        });
        void openDialog('password', { prepare: dialog => bind(dialog, address) }).then(function (dialog) {
            // (It couldn't be fetched: as if it was closed)
            if (!dialog)
                finish(false);
        });
        return waiting;
    }

    // The dialog that was fetched, for the entry at the address
    function bind(dialog: HTMLElement, address: string): void {
        modal = dialog;
        input = dialog.querySelector('#password-input')!;
        toggle = dialog.querySelector('#password-toggle')!;
        error = dialog.querySelector('#password-error')!;
        confirmButton = dialog.querySelector('#password-confirm')!;
        dialog.querySelector('#password-entry')!.textContent = fillIn(texts.isProtected, { entry: nameOf(address) });

        dialog.querySelector('#password-form')!.addEventListener('submit', function (e) {
            e.preventDefault();
            void confirm();
        });
        confirmButton.addEventListener('click', () => void confirm());
        toggle.addEventListener('click', () => setShown(input.type === 'password'));
        dialog.addEventListener('shown.bs.modal', () => input.focus());
        // Closed without unlocking: the request that needed it gets its answer as it was
        dialog.addEventListener('hidden.bs.modal', function () {
            clearInterval(countdown ?? undefined);
            countdown = null;
            finish(false);
        });

        const left = Math.ceil((waitUntil - Date.now()) / 1000);
        if (left > 0)
            waitThen(left);
    }

    function finish(unlocked: boolean): void {
        if (current === null)
            return;
        const { resolve } = current;
        current = null;
        resolve(unlocked);
        if (unlocked)
            showLockButton();
    }

    function setShown(shown: boolean): void {
        input.type = shown ? 'text' : 'password';
        toggle.setAttribute('aria-pressed', String(shown));
    }

    async function confirm(): Promise<void> {
        if (current === null || countdown !== null || confirmButton.dataset.busy === 'true')
            return;
        const address = current.address;
        setButtonBusy(confirmButton, true);
        try {
            const response = await originalFetch(address + '?unlock', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token(), 'Content-Type': 'application/json' },
                body: JSON.stringify({ password: input.value })
            });
            if (response.ok) {
                // (Before hiding it: without a fade, hiding says it is hidden at once, which counts as cancelled)
                finish(true);
                bootstrap.Modal.getOrCreateInstance(modal).hide();
                return;
            }
            const message = (await response.text()) || fillIn(texts.failed, { status: response.status });
            input.select();
            const seconds = retryAfterOf(response);
            if (response.status === 429 && seconds !== null)
                waitThen(seconds);
            else {
                showError(message);
                // A wrong password that makes the next one wait says so at once
                if (seconds !== null)
                    setTimeout(() => {
                        if (current !== null)
                            waitThen(seconds);
                    }, 1500);
            }
        } catch {
            showError(texts.connectionLost);
        } finally {
            setButtonBusy(confirmButton, false);
        }
    }

    // ---- Every request of the page's scripts

    window.fetch = async function (resource, options) {
        let response = await originalFetch(resource, options);
        // (Each round unlocks one entry: a password further in may still be needed after it)
        for (let round = 0; round < 8 && response.headers.has(REQUIRED_HEADER); round++) {
            if (!await ask(response.headers.get(REQUIRED_HEADER)!))
                return response;
            response = await originalFetch(resource, options);
        }
        return response;
    };

    window.fetchWithoutAsking = originalFetch;
    window.passwordPrompt = { ask };

    // ---- The page of a locked entry

    async function askHere(): Promise<void> {
        const prompt = document.getElementById('password-prompt');
        if (prompt && await ask(prompt.dataset.address!))
            window.location.reload();
    }
    onClickOf('password-prompt-button', askHere);
    document.addEventListener('DOMContentLoaded', askHere);

    // ---- Keeping it unlocked, and locking it again

    const lockButton = () => document.getElementById('lock-button');

    function showLockButton(): void {
        const button = lockButton();
        if (button)
            button.closest<HTMLElement>('[data-lock-item]')!.hidden = false;
        // The lock button goes first, with the same shortcut: the archive button waits until nothing is unlocked
        const zipItem = document.querySelector<HTMLElement>('[data-zip-item]');
        if (zipItem)
            zipItem.hidden = true;
    }

    let lastRenewal = Date.now();
    let toldExpired = false;
    async function renew(): Promise<void> {
        const button = lockButton();
        if (!button || button.closest<HTMLElement>('[data-lock-item]')!.hidden || Date.now() - lastRenewal < RENEW_EVERY_MS)
            return;
        lastRenewal = Date.now();
        try {
            // Not through the dialog: only when something is done with the entry is the password asked for again
            const response = await originalFetch(window.location.pathname + '?unlock=renew', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token() }
            });
            if (response.headers.has(REQUIRED_HEADER) && !toldExpired) {
                toldExpired = true;
                notify(texts.expired, 'warning');
            }
        } catch { /* tried again with the next edit */ }
    }

    // An edit counts as using the entry, saved or not
    document.addEventListener('input', renew, true);

    // The lock button of the navbar locks everything (POST ?lock); that of the toolbar only the entry's own password (POST ?lock=entry)
    async function lockAndLeave(query: string, message: string, button: HTMLElement): Promise<void> {
        setButtonBusyUntilLeaving(button);
        // Where the page goes: the folder above what was unlocked here, if the server names one (instead of the password prompt)
        let location: string | null = null;
        try {
            const response = await originalFetch(window.location.pathname + query, {
                method: 'POST',
                headers: { 'RequestVerificationToken': token() }
            });
            if (response.status === 200)
                location = (await response.json()).location;
        } catch { /* the unlocks run out by themselves */ }
        notifyAfterNavigation(message, 'info');
        // (Leaving an editor with unsaved changes asks first)
        if (location)
            window.location.assign(location);
        else
            window.location.reload();
    }

    onClickOf('lock-button', () => void lockAndLeave('?lock', texts.lockedAll, lockButton()!));
    onClickOf('lock-entry-button', () => void lockAndLeave('?lock=entry', texts.lockedEntry, document.getElementById('lock-entry-button')!));
})();
