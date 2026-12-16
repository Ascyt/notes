// The storage operations that run now (_Operations.cshtml): the button in the navbar (#operations-button) is there while any that the user
// may see runs, and opens the dialog that lists them (_OperationsModal.cshtml). The server tells them whenever they change (the live message
// 'operations', see OperationsLiveUpdates): how far each got is shown as it is told, the rows are the server's. Cancel (POST
// /?operations=cancel) asks the server to stop one; it goes from the list once it ended.
//
// One that begins or ends at the entry of the page, inside it or above it is also shown as a toast (the live message 'operationEvent', see
// OperationNotifications), which says what it is, and who started it or how it ended. Several done in one go are one toast.
(function () {
    const texts = textsOf('operations-texts');
    const content = () => document.getElementById('operations-content'); // of the dialog, while it is open
    let problems: FolderProblem[] = [];
    let operations: RunningOperation[] = [];

    const button = () => document.getElementById('operations-button');
    const token = () => document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')?.value || '';

    // An archived folder that needs attention, as the server tells it
    interface FolderProblem {
        address: string;
        href: string;
        text: string;
        isRed: boolean;
    }

    // How far each operation of the dialog got
    function showProgressOnly(): void {
        for (const row of content()?.querySelectorAll<HTMLElement>('[data-operation]') ?? []) {
            const operation = operations.find(operation => operation.id === row.dataset.operation);
            if (!operation)
                continue;
            const cancelButton = row.querySelector<HTMLButtonElement>('.operation-cancel');
            if (cancelButton)
                showCancel(cancelButton, operation);
            const detail = row.querySelector<HTMLElement>('.operation-detail')!;
            showStatus(row.querySelector<HTMLElement>('.progress')!, operation.status, detail);
            detail.title = detail.textContent!;
        }
    }

    // While the dialog is open: how far each got, and the list again (from the server) once one began or ended
    function showInDialog(): void {
        const list = content();
        if (!list)
            return;
        showProgressOnly();
        const rows = [...list.querySelectorAll<HTMLElement>('[data-operation]')];
        const problemRows = [...list.querySelectorAll<HTMLElement>('[data-problem]')];
        const shown = [...rows.map(row => row.dataset.operation), ...problemRows.map(row => row.dataset.problem + ' ' + row.dataset.problemText)];
        const told = [...operations.map(operation => operation.id), ...problems.map(problem => problem.address + ' ' + problem.text)];
        if (shown.sort().join('\n') !== told.sort().join('\n'))
            htmx.trigger(list, 'notes:refresh');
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

    live.on('problems', function (data) {
        problems = data as FolderProblem[];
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
        showInDialog();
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
    onClickOf('operations-button', () => void openDialog('operations', {
        button: button()!,
        prepare: function (dialog) {
            showInDialog();
            dialog.addEventListener('click', function (e) {
                const row = e.target instanceof Element ? e.target.closest('.operation-cancel')?.closest<HTMLElement>('[data-operation]') : null;
                if (row)
                    void cancel(row.dataset.operation!);
            });
            // The list was fetched again: how far each got is the script's to show. (What it doesn't have yet, or no more, the next message says.)
            dialog.addEventListener('htmx:load', showProgressOnly);
        }
    }));
})();
