// A button with a menu that asks something, or without it where there is nothing to choose (_ChoiceButton.cshtml):
//
//   const button = choiceButton('selection-pin');
//   button.show({ label: 'Pin...', hasMenu: true, disabledReason: null, disabledChoices: { me: 'Not now.' } });
//   button.onChosen(choice => ...);
(function () {
    window.choiceButton = function (id) {
        const group = document.getElementById(id + '-group')!;
        const menuButton = document.getElementById(id + '-menu')!;
        const directButton = document.getElementById(id)!;
        const buttons = [menuButton, directButton];

        // The menu opens with the focus in it, from where Bootstrap has the arrow keys, so that Enter takes the first that can be chosen
        menuButton.addEventListener('shown.bs.dropdown', () => group.querySelector<HTMLElement>('.dropdown-item:not([aria-disabled="true"])')?.focus());

        return {
            show(state) {
                group.classList.toggle('d-none', state === null);
                for (const item of group.querySelectorAll<HTMLElement>('[data-choice]'))
                    setButtonDisabled(item, state?.disabledChoices?.[item.dataset.choice!] ?? null);
                for (const button of buttons) {
                    const isShown = state !== null && state.hasMenu === (button === menuButton);
                    button.classList.toggle('d-none', !isShown);
                    // (A hidden button's shortcut would still work)
                    if (isShown)
                        button.setAttribute('key', button.dataset.key!);
                    else
                        button.removeAttribute('key');
                    if (state === null)
                        continue;
                    button.dataset.label = state.label;
                    button.querySelector('.selection-label')!.textContent = state.label;
                    setButtonDisabled(button, state.disabledReason);
                }
            },

            shown: () => menuButton.classList.contains('d-none') ? directButton : menuButton,

            icons: () => buttons.map(button => button.querySelector<HTMLElement>('.btn-icon')!),

            onChosen(listener) {
                directButton.addEventListener('click', () => listener(null));
                for (const item of group.querySelectorAll<HTMLElement>('[data-choice]'))
                    item.addEventListener('click', () => listener(item.dataset.choice!));
            }
        };
    };
})();
