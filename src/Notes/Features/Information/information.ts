// Opens what there is to know about the entry (_InformationModal.cshtml), from the button of the toolbar or with its shortcut.
(function () {
    onClickOf('information-button', async function () {
        // With the shortcut, the focus is where it was (in the editor, say), and goes back there
        const button = document.getElementById('information-button')!;
        const focusedBefore = document.activeElement;
        const dialog = await openDialog('information', { button, prepare: showTimes });
        if (!dialog)
            return;
        dialog.addEventListener('hidden.bs.modal', function () {
            (focusedBefore instanceof HTMLElement && focusedBefore !== document.body && focusedBefore.isConnected ? focusedBefore : button).focus();
        });
        // The key that opened it closes it too, where the browser would open its own help
        dialog.addEventListener('keydown', function (e) {
            if (!matchesShortcutOf(button, e))
                return;
            e.preventDefault();
            bootstrap.Modal.getOrCreateInstance(dialog).hide();
        });
    });

    // As the browser writes them, in its time zone
    function showTimes(dialog: HTMLElement): void {
        for (const time of dialog.querySelectorAll('time')) {
            const date = new Date(time.dateTime);
            time.textContent = date.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });
            time.title = date.toLocaleString(undefined, { dateStyle: 'full', timeStyle: 'medium' });
        }
    }
})();
