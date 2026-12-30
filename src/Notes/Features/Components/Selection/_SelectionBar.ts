// The card at the bottom of a directory listing, and all of the selecting (_SelectionBar.cshtml, which says what it is made of).
// What the selection is when the page is made comes from the server, in #selection-state, with what the selected entries are like for this
// browser (status: locked by a password, zipped, unzipped, unlocked; SelectionStatus), which every answer about the selection has too.
// The server tells the page the selection again whenever it changes (the live message 'selection'): changed in another tab, a transfer that
// begins, goes on or ends, an archived folder in it zipped or unzipped.
(function () {
    // What the selected entries need first, as they are for this browser: the addresses of the entries in each state
    interface SelectionStatus {
        locked: string[];
        unlock: string[];
        zipped: string[];
        unzipped: string[];
        unlocked: string[];
        /** What can be done with their pins, if they are all in the same directory. */
        pin?: PinOffer | null;
        /** Why some of the selected redirects can't be pinned, moved or deleted. */
        redirectsDeniedReason?: string | null;
    }

    interface RedirectName {
        /** The path of the directory it is in. */
        directory: string;
        shortName: string;
    }

    // The selection as the server last said it
    interface SelectionSnapshot {
        version: number;
        paths: string[];
        redirects?: RedirectName[];
        busy: boolean;
        canDelete: boolean;
        directoryCount: number;
        /** How far a running copy, move or delete got. */
        work?: WorkStatus | null;
        status?: SelectionStatus;
    }

    type TransferKind = 'copy' | 'move' | 'delete';

    const bar = document.getElementById('selection-bar')!;
    document.getElementById('floating-cards')!.append(bar); // last, so the messages that come in are above it
    const countText = document.getElementById('selection-count')!;
    const actions = document.getElementById('selection-actions')!;
    const copyButton = choiceButton('selection-copy');
    const moveButton = choiceButton('selection-move');
    const deleteButton = document.getElementById('selection-delete')!;
    const downloadButton = document.getElementById('selection-download')!;
    const unlockButton = document.getElementById('selection-unlock')!;
    const unzipButton = document.getElementById('selection-unzip')!;
    const zipButton = document.getElementById('selection-zip')!;
    const lockButton = document.getElementById('selection-lock')!;
    const KEEP_KEY = 'notes.selection-kept'; // the page is loaded again by the card itself: the selection stays
    const spinner = document.getElementById('selection-spinner')!;
    const progress = document.getElementById('selection-progress')!;
    const progressGroup = document.getElementById('selection-progress-group')!;
    const clearButton = document.getElementById('selection-clear')!;
    const directoryBox = document.getElementById('select-entry-button')!;
    const directory = bar.dataset.directory!;
    const createDeniedReason = bar.dataset.createDenied || null; // nothing may be copied or moved into this directory
    const canAddRedirectsForEveryone = bar.dataset.redirectsForEveryone === 'true';
    const redirectsForMeDeniedReason = bar.dataset.redirectsForMeDenied || null;
    const rows = [...document.querySelectorAll<HTMLElement>('.entry-row, .redirect-row')];
    const headers = [...document.querySelectorAll<HTMLInputElement>('.entry-select-all')];

    // What the server last said the selection is. Version and paths are only ever replaced as a whole by an answer of the server.
    let state: SelectionSnapshot = JSON.parse(document.getElementById('selection-state')!.textContent!);
    // What is selected: the paths of the entries, and for redirects the path an entry of their name would have, with a slash before it (which no
    // path of an entry has)
    let selected = selectedIn(state);
    let pending = 0;          // requests to change the selection that are on their way
    let queue: Promise<void> = Promise.resolve();
    let isTransferring = false; // a copy or move started by this tab is running

    const token = () => document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
    const isBusy = () => state.busy || isTransferring;
    const checkboxOf = (row: HTMLElement) => row.querySelector<HTMLInputElement>('.entry-select')!;
    const isChecked = (row: HTMLElement) => checkboxOf(row).checked;
    const parentOf = (path: string) => path.includes('/') ? path.slice(0, path.lastIndexOf('/')) : '';

    function selectedIn(snapshot: SelectionSnapshot): Set<string> {
        return new Set([...snapshot.paths, ...(snapshot.redirects ?? []).map(({ directory, shortName }) => '/' + (directory === '' ? '' : directory + '/') + shortName)]);
    }
    const isRedirect = (key: string) => key.startsWith('/');
    const pathOf = (key: string) => isRedirect(key) ? key.slice(1) : key;
    const isRedirectRow = (row: HTMLElement) => row.classList.contains('redirect-row');
    const keyOf = (row: HTMLElement) => (isRedirectRow(row) ? '/' : '') + row.dataset.path!;

    // ---- Showing the selection ----

    const texts = textsOf('selection-texts');
    const toolbarTexts = textsOf('selection-toggle-texts');
    const BUSY_REASON = texts.busy;

    // The directories (lower case, as the server compares paths ignoring case) with something selected somewhere inside them. Taken from the
    // selected paths alone: every directory above a selected path, so nothing has to be listed or walked for it.
    let directoriesWithSelectedInside = new Set<string>();

    function findDirectoriesWithSelectedInside(): Set<string> {
        const directories = new Set<string>();
        for (const path of [...selected].map(pathOf)) {
            // From the directory the entry is in up to the top; once one is known, so are all above it
            for (let end = path.lastIndexOf('/'); end > 0; end = path.lastIndexOf('/', end - 1)) {
                const above = path.slice(0, end).toLowerCase();
                if (directories.has(above))
                    break;
                directories.add(above);
            }
        }
        return directories;
    }

    // (A redirect has nothing inside it, whatever else has its name)
    const hasSelectedInside = (row: HTMLElement) => !isRedirectRow(row) && directoriesWithSelectedInside.has(row.dataset.path!.toLowerCase());

    // A row's box: ticked if it is selected, a dash if it isn't but something inside it is
    function setRowChecked(row: HTMLElement, checked: boolean): void {
        const box = checkboxOf(row);
        box.checked = checked;
        box.indeterminate = !checked && hasSelectedInside(row);
        row.classList.toggle('table-active', checked);
    }

    function render(): void {
        directoriesWithSelectedInside = findDirectoriesWithSelectedInside();
        for (const row of rows) {
            setRowChecked(row, selected.has(keyOf(row)));
            checkboxOf(row).disabled = isBusy();
            row.title = row.dataset.disabledReason = isBusy() ? BUSY_REASON : '';
        }
        renderHeaders();
        renderDirectoryBox();
        renderStatus();

        const count = selected.size;

        // Selected in this very directory: there is nothing to copy or move here, so the card offers Delete instead. Otherwise it is Copy and Move.
        const allHere = count > 0 && [...selected].every(key => parentOf(pathOf(key)) === directory);
        const redirectCount = [...selected].filter(isRedirect).length;
        setAvailable(deleteButton, allHere);
        setAvailable(downloadButton, count > 0 && redirectCount === 0); // everything selected may be read, which is all a download needs

        // What the selected entries need first, as they are for this browser: what a password locks can only be unlocked (nothing else can be
        // done with it, the server refuses it); otherwise what is zipped can be unzipped, and what is unzipped or unlocked zipped or locked
        const status = statusOf();
        const locked = status.locked.length > 0;
        setAvailable(unlockButton, locked);
        setLabel(unlockButton, status.unlock.length === 1 ? texts.unlockOne : texts.unlockAll);
        setAvailable(unzipButton, !locked && status.zipped.length > 0);
        setLabel(unzipButton, status.zipped.length === 1 ? texts.unzipOne : texts.unzipAll);
        setAvailable(zipButton, status.unzipped.length > 0);
        setLabel(zipButton, status.unzipped.length === 1 ? texts.zipOne : texts.zipAll);
        setAvailable(lockButton, status.unlocked.length > 0);
        setLabel(lockButton, status.unlocked.length === 1 ? texts.lockOne : texts.lockAll);

        // What the permissions allow for the selected entries themselves, as far as the server knew when they were selected. What is inside
        // a directory is checked only when it is copied, moved or deleted (and the answer says what is wrong). Moving takes the entries
        // away from where they are, so it needs what deleting needs.
        const lockedReason = locked ? texts.unlockFirst : null;
        const redirectsDeniedReason = status.redirectsDeniedReason || null;
        const removeDeniedReason = state.canDelete ? redirectsDeniedReason : texts.cantDeleteOrMove;
        // (A redirect is no entry, which nothing is created for)
        const asksForWhom = redirectCount > 0 && canAddRedirectsForEveryone;
        const isInsideSelected = [...selected].some(key => !isRedirect(key) && isDirectoryOrAbove(key));
        const putDeniedReason = lockedReason || (count > redirectCount ? createDeniedReason : null) || (isInsideSelected ? texts.notIntoItself : null)
            || (redirectCount > 0 && !asksForWhom ? redirectsForMeDeniedReason : null);
        const disabledChoices = { me: redirectsForMeDeniedReason };
        copyButton.show(allHere ? null : {
            hasMenu: asksForWhom,
            label: redirectCount === 0 ? texts.copyHere : asksForWhom ? texts.copyHereForWhom : texts.copyHereForMe,
            disabledReason: putDeniedReason,
            disabledChoices
        });
        moveButton.show(allHere ? null : {
            hasMenu: asksForWhom,
            label: redirectCount === 0 ? texts.moveHere : asksForWhom ? texts.moveHereForWhom : texts.moveHereForMe,
            disabledReason: putDeniedReason || removeDeniedReason,
            disabledChoices
        });
        setButtonDisabled(deleteButton, lockedReason || removeDeniedReason);
        setButtonDisabled(downloadButton, lockedReason);
        // (Only here, where what it does is seen)
        selectionPin.render(allHere ? status.pin ?? null : null, lockedReason || redirectsDeniedReason);
    }

    // (A page made before there was a status, or an answer without one, has nothing special selected)
    const statusOf = (): SelectionStatus => state.status || { locked: [], unlock: [], zipped: [], unzipped: [], unlocked: [] };

    function setLabel(button: HTMLElement, label: string): void {
        button.dataset.label = label;
        button.querySelector('.selection-label')!.textContent = label;
        refreshLabel(button);
    }
    const refreshLabel = (button: HTMLElement) => setButtonDisabled(button, button.dataset.disabledReason || null);

    // The top of the card: how many are selected. The boxes show a change at once, but the card shows what the server knows, so
    // until its answer is there the card is only a spinner (and is there even if nothing was selected yet).
    function renderStatus(): void {
        const count = selected.size;
        const isWaiting = pending > 0;
        // Kept while this tab's transfer is running even once the server cleared the selection, until its answer is there
        bar.hidden = count === 0 && !isWaiting && !isBusy();
        countText.classList.toggle('d-none', isWaiting); // only the spinner until the answer is there
        if (!isWaiting) {
            // Redirects are said first, as other things can be done with them. Otherwise those a password locks, as nothing else can be done now.
            const redirects = [...selected].filter(isRedirect).length;
            const locked = statusOf().locked.length;
            const others = count - (redirects || locked);
            countText.textContent = redirects + locked === 0 ? (count === 1 ? texts.oneSelected : fillIn(texts.manySelected, { count }))
                : (redirects === 1 ? texts.oneRedirectSelected
                    : redirects > 1 ? fillIn(texts.manyRedirectsSelected, { count: redirects })
                    : locked === 1 ? texts.oneLockedSelected : fillIn(texts.manyLockedSelected, { count: locked }))
                  + (others === 0 ? '' : others === 1 ? texts.andOneOther : fillIn(texts.andManyOthers, { count: others }));
            countText.dataset.count = String(count);
            countText.dataset.redirects = String(redirects);
            countText.dataset.locked = String(locked);
        }
        // What the buttons would act on is not known until the answer is there
        actions.classList.toggle('d-none', isBusy() || isWaiting);
        setAvailable(clearButton, !isBusy() && !isWaiting && count > 0); // and Escape clears the selection only while there is one
        spinner.classList.toggle('d-none', isBusy() || !isWaiting);
        renderProgress();
    }

    // What the server last said about the running transfer, if it was started elsewhere (what covers this page says it of one started here)
    function renderProgress(): void {
        const isShown = isBusy() && !isTransferring;
        progressGroup.classList.toggle('d-none', !isShown);
        if (!isShown || !state.work)
            return;
        showStatus(progress, state.work);
        progressGroup.title = describeProgress(state.work);
    }

    // Shows or hides one of the card's buttons. Its shortcut only exists while it is shown (a hidden button's would still work).
    function setAvailable(button: HTMLElement, available: boolean): void {
        button.classList.toggle('d-none', !available);
        if (available && button.dataset.key)
            button.setAttribute('key', button.dataset.key);
        else
            button.removeAttribute('key');
    }

    // Whether the entry is this directory, or one it is in
    const isDirectoryOrAbove = (path: string) => (directory + '/').toLowerCase().startsWith(path.toLowerCase() + '/');

    // The box of this very directory, in the toolbar: like that of a row, which it has in the listing above. The root can't be selected.
    const directoryState = (): SelectButtonState => directory === '' ? 'unselected'
        : [...selected].some(key => key.toLowerCase() === directory.toLowerCase()) ? 'selected'
        : directoriesWithSelectedInside.has(directory.toLowerCase()) ? 'inside' : 'unselected';

    function renderDirectoryBox(): void {
        const state = directoryState();
        showSelectButton(state, state === 'selected' ? toolbarTexts.unselectDirectory
            : state === 'inside' ? toolbarTexts.unselectInside : toolbarTexts.selectDirectory);
        setButtonDisabled(directoryBox, directory === '' ? toolbarTexts.rootNotSelectable : isBusy() ? BUSY_REASON : null);
    }

    // The box above a group of entries: checked if all are selected, a dash if only some
    function renderHeaders(): void {
        for (const header of headers) {
            const group = rows.filter(row => row.dataset.group === header.dataset.group);
            const count = group.filter(row => isChecked(row)).length;
            header.checked = count > 0 && count === group.length;
            header.indeterminate = count > 0 && count < group.length;
            header.disabled = isBusy() || group.length === 0;
            const cell = header.closest<HTMLElement>('th, .media-group-header')!;
            cell.title = cell.dataset.disabledReason = isBusy() ? BUSY_REASON : group.length === 0 ? texts.nothingToSelect : '';
        }
    }

    // Adopts the selection the server answered with, unless a newer change of this tab is on its way (which would make it flicker)
    function adopt(snapshot: SelectionSnapshot): void {
        if (snapshot.version < state.version)
            return;
        state = snapshot;
        selected = selectedIn(snapshot);
        if (pending === 0)
            render();
    }

    // ---- Talking to the server ----

    async function sync(): Promise<void> {
        try {
            const response = await fetch(window.location.pathname + '?selection', { headers: { 'Accept': 'application/json' } });
            if (response.ok)
                adopt(await response.json());
        } catch { /* offline; the next try will do */ }
    }

    // Changes are sent one after the other, so they arrive in the order they were made
    function send(action: string, keys: string[]): Promise<void> {
        const paths = keys.filter(key => !isRedirect(key));
        const redirects = keys.filter(isRedirect).map(pathOf).map(path => ({ directory: parentOf(path), shortName: path.slice(path.lastIndexOf('/') + 1) }));
        pending++;
        renderStatus();
        queue = queue.then(async () => {
            try {
                const response = await fetch(window.location.pathname + '?selection=' + action, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token(), 'Content-Type': 'application/json' },
                    body: JSON.stringify({ paths, redirects })
                });
                pending--;
                if (response.ok)
                    adopt(await response.json());
                else
                    await sync(); // e.g. a transfer is running in another tab: show what is true
            } catch {
                pending--;
                await sync();
            }
            if (pending === 0)
                render();
        });
        return queue;
    }

    const change = (keys: string[], select: boolean): Promise<void> => keys.length === 0 ? Promise.resolve() : send(select ? 'add' : 'remove', keys);

    // What the server tells: the selection as it is now. A transfer started elsewhere (another tab, or this page before it was reloaded) that
    // ended shows its result: a success cleared the selection and changed the listing. After a failure the selection is still there, and a
    // reload would clear it.
    live.on('selection', function (data) {
        const wasBusyElsewhere = state.busy && !isTransferring;
        adopt(data as SelectionSnapshot);
        if (wasBusyElsewhere && !state.busy && !isTransferring && selected.size === 0)
            window.location.reload();
    });

    // (version: that of the selection the user was asked about, where they were. redirectsFor: who has the redirects where they go; null if none
    // are selected, or none of the choice)
    async function transfer(kind: TransferKind, version = state.version, redirectsFor: string | null = null): Promise<void> {
        if (isBusy() || selected.size === 0)
            return;

        const transferred = [...selected];
        const forWhom = kind !== 'delete' && transferred.some(isRedirect) ? '&redirects=' + (redirectsFor ?? 'me') : '';
        isTransferring = true;
        render();
        // The answer comes once it is done, or once it is checked and takes longer (it then goes on without this page). Until then the page is
        // covered with how far it got, and can't be used or left, so that the answer is not lost
        const operation = live.newId();
        const { leftOutUnreadable, message, goesOn } = await whileBusy(async function (cover): Promise<{ message: string | null; leftOutUnreadable?: boolean; goesOn?: boolean }> {
            cover.follow(operation);
            try {
                const response = await fetch(window.location.pathname + '?transfer=' + kind + forWhom, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token(), 'Content-Type': 'application/json', 'Prefer': 'respond-async', ...live.operationHeaders(operation) },
                    body: JSON.stringify({ version })
                });
                if (response.status === 202)
                    return { message: null, goesOn: true };
                if (response.ok)
                    return { leftOutUnreadable: (await response.json().catch(() => ({}))).leftOutUnreadable, message: null };
                return { message: (await response.text()) || fillIn(texts.failed, { status: response.status }) };
            } catch {
                return { message: { copy: texts.copyConnectionLost, move: texts.moveConnectionLost, delete: texts.deleteConnectionLost }[kind] };
            }
        }, { blockPage: true });

        // This very directory may be gone with what was deleted: go to where the topmost deleted entry was
        const gone = kind === 'delete'
            ? transferred.filter(p => directory === p || directory.startsWith(p + '/')).sort((a, b) => a.length - b.length)[0]
            : undefined;
        const leaveGone = () => { window.location.href = '/' + parentOf(gone!).split('/').map(encodeURIComponent).join('/'); };

        if (goesOn) {
            // The selection was let go of. What it works on has a mark in the listing (_EntriesInWork.ts), and how it ends is told.
            isTransferring = false;
            if (gone !== undefined) {
                leaveGone();
                return;
            }
            await sync();
            render();
            return;
        }

        if (message === null) {
            // Done, and the selection is cleared. Reloading shows the new contents.
            const done = { copy: texts.copiedHere, move: texts.movedHere, delete: texts.deleted }[kind];
            notifyAfterNavigation(fillIn(done, {
                elements: transferred.length === 1 ? texts.oneElement : fillIn(texts.manyElements, { count: transferred.length }),
                except: leftOutUnreadable ? texts.exceptUnreadable : ''
            }));

            if (gone !== undefined)
                leaveGone();
            else
                window.location.reload();
            return;
        }

        isTransferring = false;
        await sync();
        render();
        notify(message, 'danger');
    }

    // ---- Using the boxes ----

    // Whether the row's box shows a dash: it isn't selected, but something inside it is
    const isDashed = (row: HTMLElement) => !selected.has(keyOf(row)) && hasSelectedInside(row);

    // A dash means some of it is selected, so (like the box above a group) using it unselects all of it: everything selected inside the
    // directory, at any depth. Using it again then selects the directory itself.
    function unselectInside(row: HTMLElement): void {
        const box = checkboxOf(row);
        box.checked = false;
        box.indeterminate = false; // until the server's answer is there, which makes the boxes as it says
        void change(selectedInside(row.dataset.path!), false);
    }
    const selectedInside = (path: string) => [...selected].filter(key => pathOf(key).toLowerCase().startsWith(path.toLowerCase() + '/'));

    // The box of this directory does the same as one of a row
    directoryBox.addEventListener('click', function () {
        const state = directoryState();
        void change(state === 'inside' ? selectedInside(directory) : [directory], state === 'unselected');
    });

    // A box of a single entry (clicked, or Space/shortcut while focused)
    for (const row of rows)
        checkboxOf(row).addEventListener('change', function () {
            // The browser has ticked it already, so whether it had a dash is told by the selection
            if (isDashed(row)) {
                unselectInside(row);
                return;
            }
            const checked = checkboxOf(row).checked;
            setRowChecked(row, checked); // unticked again, it gets its dash back
            renderHeaders();
            void change([keyOf(row)], checked);
        });

    // The box above a group selects all of it, or, if any of it is selected already (a tick or a dash), none of it
    for (const header of headers) {
        const group = rows.filter(row => row.dataset.group === header.dataset.group);
        header.addEventListener('change', function () {
            const select = !group.some(isChecked);
            const affected = group.filter(row => isChecked(row) !== select);
            for (const row of affected)
                setRowChecked(row, select);
            renderHeaders();
            void change(affected.map(keyOf), select);
        });

        // ...and so does a click beside it
        header.closest<HTMLElement>('th, .media-group-header')!.addEventListener('click', function (e) {
            if (e.target !== header && !(e.target as Element).closest('a') && !isBusy() && group.length > 0)
                header.click();
        });
    }

    // Pressing on a row selects it (or unselects it if it was selected), and dragging over more rows does the same to them
    // (selection-drag.ts). Pressing on a row with a dash does what its box does, and drags nothing.
    selectionDrag.bind({
        rows,
        isBusy,
        isChecked,
        isDashed,
        unselectInside,
        setRowChecked,
        renderHeaders,
        change: (changed, select) => void change(changed.map(keyOf), select)
    });

    clearButton.addEventListener('click', function () {
        if (!isBusy())
            void send('clear', []);
    });
    copyButton.onChosen(forWhom => void transfer('copy', state.version, forWhom));
    moveButton.onChosen(forWhom => void transfer('move', state.version, forWhom));
    deleteButton.addEventListener('click', async function () {
        await queue; // the counts come from the server, so wait for the changes still on their way
        if (isBusy() || selected.size === 0)
            return;
        // What it asks about is the selection as the server has it
        await openDialog('selection-delete', {
            button: deleteButton,
            prepare: dialog => dialog.querySelector('#selection-delete-confirm')!.addEventListener('click', function () {
                bootstrap.Modal.getOrCreateInstance(dialog).hide();
                void transfer('delete', Number(dialog.dataset.version));
            })
        });
    });
    // One file is downloaded as it is; more than one entry, or a directory, as an archive, made as the dialog asks
    downloadButton.addEventListener('click', async function () {
        await queue; // what is selected comes from the server, so wait for the changes still on their way
        if (isBusy() || selected.size === 0)
            return;
        if (selected.size === 1 && state.directoryCount === 0) {
            const link = document.createElement('a');
            link.href = '/' + [...selected][0].split('/').map(encodeURIComponent).join('/') + '?download';
            link.download = '';
            document.body.append(link);
            link.click();
            link.remove();
            return;
        }
        void archiveDownload.open({ kind: 'selection', version: state.version }, downloadButton);
    });

    // ---- What the selected entries need first (SelectionStatus) ----

    // The page is loaded again to show how they are now (their marks, which can be opened), with the selection as it is
    function reloadKeepingSelection(message?: string, kind?: string): void {
        if (message)
            notifyAfterNavigation(message, kind || 'info');
        try {
            sessionStorage.setItem(KEEP_KEY, '1');
        } catch { }
        window.location.reload();
    }

    // (For what else changes the listing: _EntriesInWork.ts)
    window.reloadKeepingSelection = reloadKeepingSelection;

    selectionPin.bind({
        version: async () => {
            await queue;
            return state.version;
        },
        reload: message => reloadKeepingSelection(message, 'success')
    });

    // Asks for each password in turn (the dialog of _PasswordModal.ts), the outermost first; closing the dialog stops there
    unlockButton.addEventListener('click', async function () {
        await queue;
        // (Asked of the server again after each: a folder above may have unlocked more than its own entry)
        let unlocked = 0;
        for (let round = 0; round < 50 && statusOf().unlock.length > 0; round++) {
            if (!await passwordPrompt.ask(statusOf().unlock[0]))
                break;
            unlocked++;
            await sync();
        }
        if (unlocked > 0)
            reloadKeepingSelection(texts.unlocked, 'success');
    });

    // Unzips them one after the other, covering the page with how far each got
    unzipButton.addEventListener('click', async function () {
        await queue;
        const addresses = [...statusOf().zipped];
        for (let i = 0; i < addresses.length; i++) {
            const entry = decodeURIComponent(addresses[i]).replace(/^\//, '');
            const failure = await whileBusy(cover => archiveUnzipping.waitUntilUnzipped(addresses[i], cover), { blockPage: true, message: fillIn(texts.unzippingOf, { entry, number: i + 1, count: addresses.length }) });
            if (failure !== null) {
                notify(failure, 'danger');
                return;
            }
        }
        reloadKeepingSelection(texts.unzipped, 'success');
    });

    // Zipping (?zip=entry) and locking (?lock=entry) are asked of each; the server answers at once (zipping goes on, with its bar)
    async function postToEach(button: HTMLElement, addresses: string[], query: string, message: string): Promise<void> {
        await queue;
        setButtonBusy(button, true);
        for (const address of addresses) {
            try {
                const response = await fetch(address + query, { method: 'POST', headers: { 'RequestVerificationToken': token() } });
                if (!response.ok) {
                    setButtonBusy(button, false);
                    notify((await response.text()) || fillIn(texts.failed, { status: response.status }), 'danger');
                    return;
                }
            } catch {
                setButtonBusy(button, false);
                notify(fillIn(texts.failed, { status: 0 }), 'danger');
                return;
            }
        }
        reloadKeepingSelection(message);
    }
    zipButton.addEventListener('click', () => void postToEach(zipButton, [...statusOf().unzipped], '?zip=entry', texts.zipping));
    lockButton.addEventListener('click', () => void postToEach(lockButton, [...statusOf().unlocked], '?lock=entry', texts.locked));

    // ---- Keeping up ----

    // (Another tab changing the selection, and coming back through the back button to a page as it was left, are told by the server: a page
    // that connects again is told the selection as it is now)

    // A manual reload starts afresh. (A transfer finishing reloads as well, but then there is nothing left to clear.)
    // (Not when the card itself loaded it again, to show what it did to the selected entries)
    let keptByCard = false;
    try {
        keptByCard = sessionStorage.getItem(KEEP_KEY) === '1';
        sessionStorage.removeItem(KEEP_KEY);
    } catch { }
    const navigation = performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming | undefined;
    if (navigation && navigation.type === 'reload' && selected.size > 0 && !state.busy && !keptByCard) {
        selected = new Set();
        void send('clear', []);
    }

    render();
})();
