// Pinning and unpinning what is selected (_PinButton.cshtml), for the card of the selection (_SelectionBar.ts), which says what can be done.
(function () {
    const texts = textsOf('pin-texts');
    const button = choiceButton('selection-pin');
    let isUnpinning = false;

    window.selectionPin = {
        render(offer, disabledReason) {
            isUnpinning = offer?.unpins === true;
            for (const icon of button.icons()) {
                icon.classList.toggle('fa-thumbtack', !isUnpinning);
                icon.classList.toggle('fa-thumbtack-slash', isUnpinning);
            }
            button.show(offer === null ? null : {
                hasMenu: offer.forEveryone,
                label: offer.forEveryone ? (isUnpinning ? texts.unpin : texts.pin)
                    : offer.onlyRedirects ? (isUnpinning ? texts.unpinRedirects : texts.pinRedirects)
                    : isUnpinning ? texts.unpinForMe : texts.pinForMe,
                disabledReason: disabledReason || (offer.forced ? texts.forced : null)
                    || (offer.forEveryone || offer.onlyRedirects ? null : offer.forMeDeniedReason),
                disabledChoices: { me: offer.forMeDeniedReason }
            });
        },

        bind(options) {
            button.onChosen(async function (forWhom) {
                const used = button.shown();
                const action = isUnpinning ? 'unpin' : 'pin';
                setButtonBusy(used, true);
                const failure = await post(action, forWhom ?? 'me', await options.version());
                if (failure === null) {
                    options.reload(isUnpinning ? texts.unpinned : texts.pinned);
                    return;
                }
                setButtonBusy(used, false);
                notify(failure, 'danger');
            });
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
