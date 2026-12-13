// The runner (_Runner.cshtml): Space opens a field over the top of the page, Enter goes where its query leads. Where that is, the server says
// (?runner=, RunnerHandler); the page then goes there itself. While the query is typed, what its last part matches is listed under the
// field: the arrow keys choose one (the first, unless chosen otherwise), Enter or a click goes there, Tab puts its path in the field.
// Escape, or leaving the field, closes it.
(function () {
    const form = document.getElementById('runner') as HTMLFormElement;
    const input = document.getElementById('runner-input') as HTMLInputElement;
    const busy = document.getElementById('runner-busy')!;
    const message = document.getElementById('runner-message')!;
    const panel = document.getElementById('runner-panel')!;
    const folder = document.getElementById('runner-folder')!;
    const results = document.getElementById('runner-results')!;
    const more = document.getElementById('runner-more')!;
    const hint = document.getElementById('runner-hint')!;
    const texts = textsOf('runner-texts');

    interface RunnerEntry {
        address: string;
        path: string;
        completion: string;
        name: string;
        shownName: string;
        icon: string;
        passwordLocked: boolean;
        /** Where a redirect leads; null for an entry. */
        leadsTo: string | null;
    }

    interface RunnerAnswer {
        address: string;
        path: string;
        results: RunnerEntry[];
        more: boolean;
    }

    /** The server's answer to a query: where it leads, or why it leads nowhere. */
    type Outcome = { answer: RunnerAnswer } | { error: string };

    // Asking only once typing pauses: every question walks the directories on the server
    const typingPause = 100;

    // The question that is asked now, which a newer one (or closing) cancels: only the last answer counts
    let asking: AbortController | null = null;
    let typingTimer: number | undefined;
    // The query the list shows the answer to, and which of its results is chosen
    let shownQuery: string | null = null;
    let shown: RunnerEntry[] = [];
    let chosen = 0;

    function showMessage(text: string | null): void {
        message.textContent = text ?? '';
        message.hidden = text === null;
    }

    function clearResults(): void {
        shownQuery = null;
        shown = [];
        results.replaceChildren();
        panel.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.removeAttribute('aria-activedescendant');
    }

    /** The folder the results are in, as a path from the root. */
    function folderOf(path: string): string {
        const slash = path.lastIndexOf('/');
        return slash <= 0 ? '/' : path.slice(0, slash);
    }

    function show(query: string, outcome: Outcome): void {
        if ('error' in outcome) {
            clearResults();
            shownQuery = query;
            showMessage(outcome.error);
            return;
        }

        showMessage(null);
        shownQuery = query;
        shown = outcome.answer.results;
        results.replaceChildren(...shown.map((entry, index) => {
            const link = document.createElement('a');
            link.id = 'runner-result-' + index;
            link.className = 'list-group-item list-group-item-action runner-result';
            link.href = entry.address;
            link.tabIndex = -1;
            link.setAttribute('role', 'option');
            // (It may lead to another site, which isn't told the path of the page)
            link.rel = 'noopener noreferrer';

            const icon = document.createElement('i');
            icon.className = entry.icon + ' runner-result-icon';
            const name = document.createElement('span');
            name.className = 'runner-result-name';
            name.textContent = entry.shownName;
            link.append(icon, name);
            // A title stands in for the file name in the listing; the name is what the address and Tab go by. Of a redirect, where it leads.
            const detail = entry.leadsTo !== null ? '→ ' + entry.leadsTo : entry.shownName !== entry.name ? entry.name : null;
            if (detail !== null) {
                const fileName = document.createElement('span');
                fileName.className = 'runner-result-file-name small text-secondary';
                fileName.textContent = detail;
                link.append(fileName);
            }
            if (entry.passwordLocked) {
                const lock = document.createElement('i');
                lock.className = 'fa-solid fa-lock fa-xs text-warning';
                lock.title = texts.passwordLocked;
                lock.setAttribute('aria-label', texts.passwordLocked);
                link.append(lock);
            }
            return link;
        }));
        // (The root is in no folder)
        folder.textContent = shown.length > 0 && shown[0].path !== '/' ? folderOf(shown[0].path) : '';
        folder.hidden = folder.textContent === '';
        more.hidden = !outcome.answer.more;
        panel.hidden = false;
        input.setAttribute('aria-expanded', 'true');
        choose(0);
    }

    function choose(index: number): void {
        if (shown.length === 0)
            return;
        chosen = Math.max(0, Math.min(index, shown.length - 1));
        results.querySelectorAll('.runner-result').forEach((link, i) => {
            link.classList.toggle('chosen', i === chosen);
            link.setAttribute('aria-selected', String(i === chosen));
        });
        const link = document.getElementById('runner-result-' + chosen)!;
        input.setAttribute('aria-activedescendant', link.id);
        link.scrollIntoView({ block: 'nearest' });
    }

    /** Asks the server where the query leads and lists it; null if it was cancelled by a newer question (or closing). */
    async function lookUp(query: string): Promise<Outcome | null> {
        window.clearTimeout(typingTimer);
        asking?.abort();
        const controller = asking = new AbortController();
        busy.hidden = false;
        try {
            const response = await fetch(window.location.pathname + '?runner=' + encodeURIComponent(query),
                { headers: { 'Accept': 'application/json' }, signal: controller.signal });
            const outcome: Outcome = response.ok ? { answer: await response.json() as RunnerAnswer }
                : { error: response.status === 404 ? texts.nothingFound : response.status === 400 ? texts.tooLong : texts.failed };
            show(query, outcome);
            return outcome;
        } catch (e) {
            if (controller.signal.aborted)
                return null;
            const outcome = { error: texts.failed };
            show(query, outcome);
            return outcome;
        } finally {
            if (asking === controller) {
                asking = null;
                busy.hidden = true;
            }
        }
    }

    /** What the list shows for the query in the field now, asked first where it shows an earlier one. */
    async function currentOutcome(): Promise<{ query: string, entries: RunnerEntry[] } | null> {
        const query = input.value.trim();
        if (query === '')
            return null;
        if (shownQuery === query && shown.length > 0)
            return { query, entries: shown };
        if (shownQuery === query)
            return null; // It leads nowhere, which the message says
        const outcome = await lookUp(query);
        return outcome !== null && 'answer' in outcome && input.value.trim() === query ? { query, entries: shown } : null;
    }

    function open(): void {
        form.hidden = false;
        input.focus();
        input.select();
        // What was typed when it was last open is asked again: the entries may have changed since
        if (input.value.trim() !== '')
            void lookUp(input.value.trim());
    }

    function close(): void {
        window.clearTimeout(typingTimer);
        asking?.abort();
        asking = null;
        busy.hidden = true;
        showMessage(null);
        clearResults();
        form.hidden = true;
        if (document.activeElement === input)
            input.blur();
    }

    async function go(): Promise<void> {
        const current = await currentOutcome();
        if (current !== null)
            document.getElementById('runner-result-' + chosen)!.click(); // As its link goes (see rel)
    }

    async function complete(): Promise<void> {
        const current = await currentOutcome();
        if (current === null)
            return;
        input.value = current.entries[chosen].completion;
        void lookUp(input.value);
    }

    // Space (the hint's shortcut, see shortcuts.ts) opens it; the hint itself is only there to be read
    hint.addEventListener('shortcut', e => {
        e.preventDefault();
        open();
    });

    form.addEventListener('submit', e => {
        e.preventDefault();
        void go();
    });

    input.addEventListener('input', () => {
        window.clearTimeout(typingTimer);
        const query = input.value.trim();
        if (query === '') {
            asking?.abort();
            showMessage(null);
            clearResults();
            return;
        }
        // The list stays as it is until the answer to the new query is there, so that it doesn't flicker
        typingTimer = window.setTimeout(() => void lookUp(query), typingPause);
    });

    input.addEventListener('keydown', e => {
        if (e.key === 'Escape') {
            e.preventDefault();
            close();
        } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
            e.preventDefault();
            choose(chosen + (e.key === 'ArrowDown' ? 1 : -1));
        } else if (e.key === 'Tab' && !e.shiftKey && !e.ctrlKey && !e.altKey && input.value.trim() !== '') {
            // Tab completes, rather than leaving (and closing) the runner while something is typed
            e.preventDefault();
            void complete();
        }
    });

    // The pointer chooses what it is over; clicking keeps the focus in the field, so that the runner stays open until the link is followed
    results.addEventListener('mousemove', e => {
        const link = (e.target as Element).closest('.runner-result');
        if (link !== null)
            choose([...results.children].indexOf(link));
    });
    results.addEventListener('mousedown', e => e.preventDefault());

    // Leaving it (a click elsewhere, Shift+Tab) closes it, unless the focus stays inside
    form.addEventListener('focusout', e => {
        if (!(e.relatedTarget instanceof Node && form.contains(e.relatedTarget)))
            close();
    });
})();
