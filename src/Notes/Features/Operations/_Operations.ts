// The storage operations that run now (_Operations.cshtml): the button in the navbar (#operations-button) is there while any that the user
// may see runs, and the dialog lists them. The server tells the list whenever it changes (the live message 'operations', see
// OperationsLiveUpdates). Cancel (POST /?operations=cancel) asks the server to stop one; it goes from the list once it ended.
//
// One that begins or ends at the entry of the page, inside it or above it is also shown as a toast (the live message 'operationEvent', see
// OperationNotifications), which says what it is, and who started it or how it ended. Several done in one go are one toast.
(function () {
    const modal = document.getElementById('operations-modal')!;
    const list = document.getElementById('operations-list')!;
    const nothing = document.getElementById('operations-nothing')!;
    const texts = textsOf('operations-texts');
    const problemsPart = document.getElementById('problems-part')!;
    const problemsList = document.getElementById('problems-list')!;
    let open = false;
    let problems: FolderProblem[] = [];
    let operations: RunningOperation[] = [];

    const button = () => document.getElementById('operations-button');
    const token = () => document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')?.value || '';

    // Each with its parts (and theirs) after it. A part whose operation isn't in the list (it isn't the user's to see) stands on its own.
    function inOrder(): { operation: RunningOperation; depth: number }[] {
        const ids = new Set(operations.map(operation => operation.id));
        const withParts = (operation: RunningOperation, depth: number): { operation: RunningOperation; depth: number }[] => [
            { operation, depth },
            ...operations.filter(part => part.partOf === operation.id).flatMap(part => withParts(part, depth + 1))
        ];
        return operations.filter(operation => !operation.partOf || !ids.has(operation.partOf))
            .flatMap(operation => withParts(operation, 0));
    }

    // The row of an operation: what it is, its bar and what it does now in one line, and what changes of them as it goes on
    interface Row {
        element: HTMLElement;
        update(operation: RunningOperation, depth: number): void;
    }

    function rowOf(operation: RunningOperation): Row {
        const element = document.createElement('li');
        element.className = 'list-group-item';
        element.dataset.operation = operation.id;

        const head = document.createElement('div');
        head.className = 'd-flex justify-content-between align-items-start gap-2';
        const what = document.createElement('div');
        const title = document.createElement('div');
        title.className = 'fw-semibold operation-title';
        title.textContent = operation.title;
        const where = document.createElement('div');
        where.className = 'small text-secondary';
        const link = document.createElement('a');
        link.href = operation.directory;
        link.className = 'operation-directory';
        link.textContent = decodeURIComponent(operation.directory);
        const by = document.createElement('span');
        by.className = 'operation-user';
        by.textContent = ' · ' + fillIn(texts.startedBy, { user: operation.user });
        where.append(link, by);
        what.append(title, where);
        head.append(what);

        const cancelButton = document.createElement('button');
        cancelButton.type = 'button';
        cancelButton.className = 'btn btn-sm btn-outline-danger operation-cancel';
        cancelButton.addEventListener('click', () => void cancel(operation.id));
        // (A part is cancelled with what it is for)
        if (!operation.partOf)
            head.append(cancelButton);

        // The bar (or an hourglass or spinner, see showStatus)
        const progress = document.createElement('div');
        progress.className = 'd-flex align-items-center gap-2 mt-2';
        const bar = document.createElement('div');
        bar.className = 'progress flex-grow-1';
        bar.setAttribute('role', 'progressbar');
        bar.setAttribute('aria-label', operation.title);
        const fill = document.createElement('div');
        fill.className = 'progress-bar progress-bar-striped progress-bar-animated';
        bar.appendChild(fill);
        progress.appendChild(bar);
        const detail = document.createElement('div');
        detail.className = 'small text-secondary text-truncate mt-1 operation-detail';
        element.append(head, progress, detail);

        return {
            element,
            update(now, depth) {
                element.style.paddingLeft = depth > 0 ? 1 + 1.5 * depth + 'rem' : '';
                if (depth > 0)
                    element.dataset.partOf = now.partOf!;
                showCancel(cancelButton, now);
                showStatus(bar, now.status, detail);
                detail.title = detail.textContent!;
            }
        };
    }

    // An archived folder that needs attention, as the server tells it
    interface FolderProblem {
        address: string;
        href: string;
        text: string;
        isRed: boolean;
    }

    // The rows shown, by the id of their operation: they stay while it runs, so that its button keeps the focus, and its spinner goes on
    const shownRows = new Map<string, Row>();

    function showList(): void {
        const ordered = inOrder();
        for (const [id, row] of shownRows)
            if (!operations.some(operation => operation.id === id)) {
                row.element.remove();
                shownRows.delete(id);
            }
        ordered.forEach(({ operation, depth }, index) => {
            let row = shownRows.get(operation.id);
            if (!row) {
                row = rowOf(operation);
                shownRows.set(operation.id, row);
            }
            row.update(operation, depth);
            if (list.children[index] !== row.element)
                list.insertBefore(row.element, list.children[index] ?? null);
        });
        nothing.hidden = ordered.length > 0;
    }

    // ---- Cancelling

    // Those that were cancelled, as far as this page knows: also once they are no longer told of, for what waited for one
    const cancelled = new Set<string>();

    function showCancel(button: HTMLButtonElement, operation: RunningOperation): void {
        const cancelling = operation.cancelling || cancelled.has(operation.id);
        button.textContent = cancelling ? texts.cancelling : texts.cancel;
        button.disabled = !operation.canCancel || cancelling || operation.status.isFinishing === true;
        button.title = !operation.canCancel ? texts.mayNotCancel : operation.status.isFinishing && !cancelling ? texts.isFinishing : '';
    }

    async function cancel(id: string): Promise<void> {
        cancelled.add(id);
        changed();
        let problem: string | null = null;
        try {
            const response = await fetch('/?operations=cancel', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token(), 'Content-Type': 'application/json' },
                body: JSON.stringify({ id })
            });
            if (!response.ok)
                problem = (await response.text()) || fillIn(texts.cancelFailed, { status: response.status });
        } catch {
            problem = fillIn(texts.cancelFailed, { status: 0 });
        }
        if (problem === null)
            return;
        // (One the server refused goes on, and is shown as it was)
        cancelled.delete(id);
        notify(problem, 'danger');
        changed();
    }

    // ---- The archived folders that need attention

    function showProblems(): void {
        problemsPart.hidden = problems.length === 0;
        problemsList.replaceChildren(...problems.map(function (problem) {
            const row = document.createElement('li');
            row.className = 'list-group-item';
            const mark = document.createElement('i');
            mark.className = `fa-solid fa-triangle-exclamation me-2 ${problem.isRed ? 'text-danger' : 'text-warning'}`;
            const link = document.createElement('a');
            link.href = problem.href;
            link.textContent = problem.address;
            const text = document.createElement('div');
            text.className = 'small text-secondary';
            text.textContent = problem.text;
            row.append(mark, link, text);
            return row;
        }));
    }

    live.on('problems', function (data) {
        problems = data as FolderProblem[];
        showProblems();
        changed();
    });

    // (Found while the page is open: once, with a link unless the page is there)
    live.on('problemFound', function (data) {
        const found = data as { text: string; address: string };
        notify(found.text, 'warning', { link: found.address !== location.pathname ? { text: texts.openLink, href: found.address } : undefined });
    });

    // ---- What the server tells

    const changeHandlers: (() => void)[] = [];

    function changed(): void {
        const operationsButton = button();
        if (operationsButton)
            operationsButton.closest<HTMLElement>('[data-operations-item]')!.hidden = operations.length === 0 && problems.length === 0;
        document.querySelectorAll<HTMLElement>('[data-problems-mark]').forEach(mark => mark.hidden = problems.length === 0);
        if (open)
            showList();
        changeHandlers.forEach(handler => handler());
    }

    // (For what covers the page while one runs that was started on it, see whileBusy in site.ts)
    window.runningOperations = {
        find: id => operations.find(operation => operation.id === id),
        partsOf: id => operations.filter(operation => operation.partOf === id),
        onChange: handler => changeHandlers.push(handler),
        cancel,
        wasCancelled: id => cancelled.has(id),
        showCancel
    };

    live.on('operations', function (data) {
        operations = data as RunningOperation[];
        for (const operation of operations)
            if (operation.cancelling)
                cancelled.add(operation.id);
        changed();
    });

    // (Began: null)
    const TOAST_KINDS: Record<string, string> = { done: 'success', stopped: 'warning', failed: 'danger' };
    live.on('operationEvent', function (data) {
        const happened = data as { outcome: string | null; text: string; address: string | null };
        // (One that failed leads to where it is, unless the page is there)
        const link = happened.address && happened.address !== location.pathname ? { text: texts.openLink, href: happened.address } : undefined;
        notify(happened.text, happened.outcome === null ? 'info' : TOAST_KINDS[happened.outcome] ?? 'info', { link });
    });
    onClickOf('operations-button', function () {
        bootstrap.Modal.getOrCreateInstance(modal).show();
    });
    modal.addEventListener('show.bs.modal', function () {
        open = true;
        showList();
    });
    modal.addEventListener('hidden.bs.modal', function () {
        open = false;
    });
})();
