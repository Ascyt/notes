// The account page (Account.cshtml): the switch of the preferences, and resetting the local ones. All preferences are edited on a page of
// their own (_AccountPreferences.cshtml).
(function () {
    const texts = textsOf('account-texts');

    // Both change what every page shows, this one too: it is loaded again
    function reloadWith(message: string): void {
        notifyAfterNavigation(message, 'success');
        window.location.reload();
    }

    async function switchTo(box: HTMLInputElement): Promise<void> {
        const enabled = box.checked;
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        setSwitchBusy(box, true);
        let problem: string | null = null;
        try {
            const response = await fetch(`${window.location.pathname}?enablePreferences=${enabled}`, {
                method: 'POST',
                headers: { 'RequestVerificationToken': token }
            });
            if (!response.ok)
                problem = (await response.text()) || fillIn(texts.saveFailed, { status: response.status });
        } catch {
            problem = fillIn(texts.saveFailed, { status: 'network error' });
        }
        if (problem === null) {
            reloadWith(enabled ? texts.preferencesWereEnabled : texts.preferencesWereDisabled);
            return;
        }
        setSwitchBusy(box, false);
        box.checked = !enabled;
        box.focus();
        notify(problem, 'danger');
    }

    const switchBox = document.getElementById('enable-preferences') as HTMLInputElement;
    switchBox.addEventListener('change', () => void switchTo(switchBox));

    onClickOf('reset-local-button', function () {
        if (!window.confirm(texts.resetLocalConfirm))
            return;
        // What the pages saved by themselves (the theme, the zoom, …) too. Drafts and uploads that are under way are kept
        try {
            localPreferences.clear();
        } catch {
        }
        reloadWith(texts.localWasReset);
    });
})();
