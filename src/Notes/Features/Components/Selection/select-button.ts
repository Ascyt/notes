// How the box in the toolbar (#select-entry-button) looks: for an open file (selection-toggle.ts) and for the directory whose listing it is
// above (_SelectionBar.ts).
//
//   showSelectButton('selected', 'Unselect this file')    'selected', 'unselected', or 'inside' for a dash: only something inside it is
(function () {
    const icons: Record<SelectButtonState, string[]> = {
        selected: ['fa-solid', 'fa-square-check'],
        inside: ['fa-solid', 'fa-square-minus'],
        unselected: ['fa-regular', 'fa-square']
    };

    window.showSelectButton = function (state, label) {
        const button = document.getElementById('select-entry-button')!;
        button.classList.toggle('text-primary', state !== 'unselected');
        button.classList.toggle('text-body', state === 'unselected');
        const icon = button.querySelector('.btn-icon')!;
        icon.classList.remove(...Object.values(icons).flat());
        icon.classList.add(...icons[state]);
        button.dataset.label = label;
        button.setAttribute('aria-label', label);
        setButtonDisabled(button, button.dataset.disabledReason || null); // makes the tooltip from the label again
    };
})();
