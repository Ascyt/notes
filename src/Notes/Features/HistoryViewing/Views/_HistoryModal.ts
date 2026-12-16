// Choosing an earlier state of the current file or directory (_HistoryModal.cshtml, which says how it works): the dialog behind the
// History button of the toolbar, fetched when it opens with the times at which the entry can be seen. The name of the parameter and the kind
// of the entry come from the server, as data- attributes of the dialog.
(function () {
    // A time range in which the entry can be seen: after the commit of a state, up to `until` (null: now)
    interface VisibleTimeRange {
        after: Date;
        until: Date | null;
    }

    const texts = textsOf('history-texts-modal');

    // What datetime-local reads and writes: the local time, to the second (the states are), without a time zone
    function toLocalInputValue(date: Date): string {
        const pad = (number: number) => String(number).padStart(2, '0');
        return date.getFullYear() + '-' + pad(date.getMonth() + 1) + '-' + pad(date.getDate())
            + 'T' + pad(date.getHours()) + ':' + pad(date.getMinutes()) + ':' + pad(date.getSeconds());
    }

    function displayInLocalTime(date: Date): string {
        return date.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' });
    }

    function bind(dialog: HTMLElement): void {
        const parameter = dialog.dataset.beforeParameter!;
        const input = dialog.querySelector<HTMLInputElement>('#history-before')!;
        const apply = dialog.querySelector<HTMLElement>('#history-apply')!;
        const problemText = dialog.querySelector('#history-problem')!;

        // The server lists the times in UTC: shown in the browser's time zone
        const visibleTimes: VisibleTimeRange[] = [];
        for (const item of dialog.querySelectorAll<HTMLElement>('#history-times [data-after]')) {
            const range = { after: new Date(item.dataset.after!), until: item.dataset.until ? new Date(item.dataset.until) : null };
            visibleTimes.push(range);
            item.textContent = fillIn(texts.seenBetween, {
                after: displayInLocalTime(range.after),
                until: range.until ? displayInLocalTime(range.until) : texts.now
            });
        }

        // Why the time in the field can't be viewed, or null if it can
        function whyTimeCantBeViewed(): string | null {
            if (input.value === '')
                return texts.chooseATime;
            const date = new Date(input.value); // a datetime-local value is read as local time
            if (isNaN(date.getTime()))
                return texts.notATime;
            if (date.getTime() > Date.now())
                return texts.inTheFuture;
            // (Where the times aren't known, the server says what can be seen)
            if (dialog.dataset.timesKnown === 'true' && !visibleTimes.some(range => date > range.after && (range.until === null || date <= range.until)))
                return dialog.dataset.kind === 'file' ? texts.fileCantBeSeenThen : texts.directoryCantBeSeenThen;
            return null;
        }

        function updateViewButton(): void {
            const problem = whyTimeCantBeViewed();
            setButtonDisabled(apply, problem);
            problemText.textContent = problem || '';
            input.classList.toggle('is-invalid', problem !== null);
        }

        const now = new Date();
        input.max = toLocalInputValue(now);
        // (The oldest is last)
        if (visibleTimes.length > 0)
            input.min = toLocalInputValue(visibleTimes[visibleTimes.length - 1].after);
        // The state that is shown, if it is an earlier one; otherwise now, to go back from
        const current = new Date(new URLSearchParams(window.location.search).get(parameter) || '');
        input.value = toLocalInputValue(isNaN(current.getTime()) ? now : current);
        updateViewButton();

        dialog.addEventListener('shown.bs.modal', () => input.focus());
        input.addEventListener('input', updateViewButton);
        dialog.querySelector('#history-form')!.addEventListener('submit', function (e) {
            e.preventDefault();
            updateViewButton();
            if (whyTimeCantBeViewed() !== null)
                return;

            // Only the time: the other views (?edit and the like) change things, which an earlier state can't
            const before = new Date(input.value).toISOString().replace(/\.\d{3}Z$/, 'Z');
            // (Digits, '-', ':', 'T' and 'Z' need no escaping in a query, and stay readable)
            window.location.href = window.location.pathname + '?' + parameter + '=' + before;
        });
    }

    onClickOf('history-button', () => void openDialog('history', {
        button: document.getElementById('history-button')!,
        query: { kind: document.getElementById('history-texts-modal')!.dataset.kind! },
        prepare: bind
    }));
})();
