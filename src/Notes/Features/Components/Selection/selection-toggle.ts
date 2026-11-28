// The box of an open file in the toolbar (#select-entry-button, _SelectionToggle.cshtml): selects the file, or unselects it, as its box in
// the listing does, and shows which it is now (its icon, color and label). The selection is the same one the listing's card shows.
(function () {
    const button = document.getElementById('select-entry-button');
    if (!button)
        return;
    const { path } = JSON.parse(document.getElementById('selection-toggle-state')!.textContent!) as { path: string };
    const texts = textsOf('selection-toggle-texts');
    const icon = button.querySelector('.btn-icon')!;
    let isSelected = button.classList.contains('text-primary');
    let isSending = false;

    function show(selected: boolean): void {
        isSelected = selected;
        button!.classList.toggle('text-primary', selected);
        button!.classList.toggle('text-body', !selected);
        icon.classList.remove('fa-solid', 'fa-regular', 'fa-square-check', 'fa-square');
        icon.classList.add(...(selected ? ['fa-solid', 'fa-square-check'] : ['fa-regular', 'fa-square']));
        const label = selected ? texts.unselectFile : texts.selectFile;
        button!.dataset.label = label;
        button!.setAttribute('aria-label', label);
        setButtonDisabled(button!, null); // makes the tooltip from the label again
    }

    onClickOf('select-entry-button', async function () {
        if (isSending)
            return;
        isSending = true;
        try {
            const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
            const response = await fetch(window.location.pathname + '?selection=' + (isSelected ? 'remove' : 'add'), {
                method: 'POST',
                headers: { 'RequestVerificationToken': token, 'Content-Type': 'application/json' },
                body: JSON.stringify({ paths: [path] })
            });
            if (!response.ok) {
                // (A copy or move running in another tab, say: the server says why, where it does)
                notify((await response.text()).trim() || texts.selectionNotChanged, 'warning');
                return;
            }
            // What the server says the selection is now
            const selection = await response.json() as { paths: string[] };
            show(selection.paths.some(selected => selected.toLowerCase() === path.toLowerCase()));
        } catch {
            notify(texts.selectionNotChanged, 'danger');
        } finally {
            isSending = false;
        }
    });
})();
