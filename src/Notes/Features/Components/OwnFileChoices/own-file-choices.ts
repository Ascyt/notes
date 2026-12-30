// The boxes for the app's own files in an archive (_OwnFileChoices.cshtml), in the dialogs of an upload and of a download:
//
//   ownFileChoices.ticked(part)          the names of the files whose boxes are ticked, of those that are shown and can be
//   ownFileChoices.unticked(part)        those of the others that are shown
//   ownFileChoices.show(part, names)     shows only the boxes for these files (none: hides all of the part)
(function () {
    const boxesIn = (part: HTMLElement) => [...part.querySelectorAll<HTMLElement>('.own-file-choice')].filter(choice => !choice.hidden)
        .map(choice => ({ name: choice.dataset.ownFile!, box: choice.querySelector<HTMLInputElement>('input')! }));

    const ticked = (part: HTMLElement) => boxesIn(part).filter(({ box }) => box.checked && !box.disabled).map(({ name }) => name);
    const unticked = (part: HTMLElement) => boxesIn(part).filter(({ box }) => !box.checked).map(({ name }) => name);

    function show(part: HTMLElement, names: ReadonlySet<string>): void {
        for (const choice of part.querySelectorAll<HTMLElement>('.own-file-choice'))
            choice.hidden = !names.has(choice.dataset.ownFile!);
        part.hidden = boxesIn(part).length === 0;
    }

    window.ownFileChoices = { ticked, unticked, show };
})();
