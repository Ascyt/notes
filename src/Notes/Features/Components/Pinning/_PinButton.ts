// Pinning and unpinning what is selected (_PinButton.cshtml), for the card of the selection (_SelectionBar.ts), which says what can be done.
(function () {
    const texts = textsOf('pin-texts');
    const group = document.getElementById('selection-pin-group')!;
    const menuButton = document.getElementById('selection-pin-menu')!;
    const directButton = document.getElementById('selection-pin')!;
    let isUnpinning = false;

    function show(button: HTMLElement, isShown: boolean, label: string, disabledReason: string | null): void {
        button.classList.toggle('d-none', !isShown);
        // (A hidden button's shortcut would still work)
        if (isShown)
            button.setAttribute('key', button.dataset.key!);
        else
            button.removeAttribute('key');
        button.dataset.label = label;
        button.querySelector('.selection-label')!.textContent = label;
        const icon = button.querySelector('.btn-icon')!;
        icon.classList.toggle('fa-thumbtack', !isUnpinning);
        icon.classList.toggle('fa-thumbtack-slash', isUnpinning);
        setButtonDisabled(button, disabledReason);
    }

    // The menu opens with the focus in it, from where Bootstrap has the arrow keys, so that Enter pins for the user
    menuButton.addEventListener('shown.bs.dropdown', () => group.querySelector<HTMLElement>('.dropdown-item')!.focus());

    window.selectionPin = {
        render(offer, disabledReason) {
            group.classList.toggle('d-none', offer === null);
            isUnpinning = offer?.unpins === true;
            const hasMenu = offer?.forEveryone === true;
            const reason = disabledReason || (offer?.forced ? texts.forced : null);
            show(menuButton, offer !== null && hasMenu, isUnpinning ? texts.unpin : texts.pin, reason);
            show(directButton, offer !== null && !hasMenu, isUnpinning ? texts.unpinForMe : texts.pinForMe, reason);
        },

        bind(options) {
            async function run(forWhom: string): Promise<void> {
                const button = menuButton.classList.contains('d-none') ? directButton : menuButton;
                const action = isUnpinning ? 'unpin' : 'pin';
                setButtonBusy(button, true);
                const failure = await post(action, forWhom, await options.version());
                if (failure === null) {
                    options.reload(isUnpinning ? texts.unpinned : texts.pinned);
                    return;
                }
                setButtonBusy(button, false);
                notify(failure, 'danger');
            }
            for (const button of group.querySelectorAll<HTMLElement>('[data-pin-for]'))
                button.addEventListener('click', () => void run(button.dataset.pinFor!));
        }
    };

    // Null once it is done, otherwise why not
    async function post(action: string, forWhom: string, version: number): Promise<string | null> {
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        try {
            const response = await fetch(`${window.location.pathname}?${action}=${forWhom}`, {
                method: 'POST',
                headers: { 'RequestVerificationToken': token, 'Content-Type': 'application/json' },
                body: JSON.stringify({ version })
            });
            return response.ok ? null : (await response.text()) || fillIn(texts.failed, { status: response.status });
        } catch {
            return fillIn(texts.failed, { status: 0 });
        }
    }
})();
