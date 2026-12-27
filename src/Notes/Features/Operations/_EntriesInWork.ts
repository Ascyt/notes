// The entries of the listing that a storage operation works on (_EntriesInWork.cshtml): each has the bar of that operation after its name, and
// those on their way into the directory are listed above the entries. The server tells them with the operations (the live message
// 'operations', see OperationsForPages). Once such an operation is done, the listing is loaded again (_Operations.ts says when one ended).
(function () {
    const arriving = document.getElementById('entries-arriving')!;
    const copyOf = (template: string) =>
        (document.getElementById(template) as HTMLTemplateElement).content.firstElementChild!.cloneNode(true) as HTMLElement;

    /** The marks by operation and entry, each with what goes when it does (for one on its way: all of its line). */
    const marks = new Map<string, { mark: HTMLElement; whole: HTMLElement }>();
    /** The operations that worked on something here, also once they ended. */
    const seen = new Set<string>();

    function add(entry: EntryInWork): { mark: HTMLElement; whole: HTMLElement } | null {
        const mark = copyOf('entry-in-work');
        if (entry.isArriving) {
            const line = copyOf('entry-arriving');
            line.dataset.arriving = entry.path;
            line.querySelector('.entry-arriving-name')!.textContent = entry.name;
            line.append(mark);
            arriving.append(line);
            return { mark, whole: line };
        }
        // (In a table the name is in the first cell, in the grid of media under the picture)
        const row = [...document.querySelectorAll<HTMLElement>('.entry-row')]
            .find(row => row.dataset.path!.toLowerCase() === entry.path.toLowerCase());
        const place = row?.querySelector('td, .media-caption');
        if (!place)
            return null;
        place.append(mark);
        return { mark, whole: mark };
    }

    function show(operation: RunningOperation, mark: HTMLElement): void {
        const progress = mark.querySelector<HTMLElement>('.progress')!;
        progress.setAttribute('aria-label', operation.title);
        showStatus(progress, operation.status);
        mark.querySelector('.entry-in-work-detail')!.textContent = describeStep(operation.status);
        mark.title = operation.title + ': ' + describeProgress(operation.status);
    }

    live.on('operations', function (data) {
        const told = new Set<string>();
        for (const operation of data as RunningOperation[])
            for (const entry of operation.entries) {
                const key = operation.id + ' ' + entry.path;
                told.add(key);
                seen.add(operation.id);
                const shown = marks.get(key) ?? add(entry);
                if (!shown)
                    continue;
                marks.set(key, shown);
                show(operation, shown.mark);
            }
        for (const [key, { whole }] of marks)
            if (!told.has(key)) {
                whole.remove();
                marks.delete(key);
            }
        arriving.hidden = arriving.childElementCount === 0;
    });

    const reload = () => window.reloadKeepingSelection ? window.reloadKeepingSelection() : window.location.reload();

    // Whether loading the page again takes nothing away: no dialog, nothing that runs (an upload), nothing being typed (a new name)
    const isFree = () => !isBusy() && !document.querySelector('.modal.show')
        && !document.activeElement?.matches('textarea, input:not([type="checkbox"], [type="radio"], [type="button"])');

    // Looked at again and again, as nothing tells when all of that has ended
    const LOOKS_EVERY = 300; // ms
    let waiting: number | undefined;

    window.entriesInWork = {
        done(id, message, kind) {
            if (!seen.has(id))
                return false;
            if (isFree()) {
                notifyAfterNavigation(message, kind);
                reload();
                return true;
            }
            waiting ??= window.setInterval(function () {
                if (!isFree())
                    return;
                window.clearInterval(waiting);
                reload();
            }, LOOKS_EVERY);
            return false;
        }
    };
})();
