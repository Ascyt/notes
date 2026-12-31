// The runner (_Runner.cshtml): Space opens a field at the top left of the page, Enter goes where its query leads. Where that is, the server says
// (?runner=, RunnerHandler), with the list of what its last part matches (_RunnerResults.cshtml), which is shown under the field while the
// query is typed; the page then goes there itself. In the list the arrow keys choose one (the first, unless chosen
// otherwise), Enter or a click goes there, Tab puts its path in the field. At the right of the chosen one is its card, which is loaded after the
// list (reference-cards.ts). Escape, or leaving the field, closes it.
(function () {
    const form = document.getElementById('runner') as HTMLFormElement;
    const input = document.getElementById('runner-input') as HTMLInputElement;
    const busy = document.getElementById('runner-busy')!;
    const message = document.getElementById('runner-message')!;
    const panel = document.getElementById('runner-panel')!;
    const hint = document.getElementById('runner-hint')!;
    const texts = textsOf('runner-texts');

    /** The server's answer to a query: the list of where it leads, or why it leads nowhere. */
    type Outcome = { list: string } | { error: string };

    // Asking only once typing pauses: every question walks the directories on the server
    const typingPause = 100;

    // The question that is asked now, which a newer one (or closing) cancels: only the last answer counts
    let asking: AbortController | null = null;
    let typingTimer: number | undefined;
    // The query the list shows the answer to, and which of its results is chosen
    let shownQuery: string | null = null;
    let shown: HTMLAnchorElement[] = [];
    let chosen = 0;

    function showMessage(text: string | null): void {
        message.textContent = text ?? '';
        message.hidden = text === null;
    }

    function clearResults(): void {
        shownQuery = null;
        shown = [];
        panel.replaceChildren();
        panel.hidden = true;
        entryCards.close();
        input.setAttribute('aria-expanded', 'false');
        input.removeAttribute('aria-activedescendant');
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
        panel.innerHTML = outcome.list;
        shown = [...panel.querySelectorAll<HTMLAnchorElement>('.runner-result')];
        panel.hidden = false;
        input.setAttribute('aria-expanded', 'true');
        choose(0);
    }

    function choose(index: number): void {
        if (shown.length === 0)
            return;
        chosen = Math.max(0, Math.min(index, shown.length - 1));
        shown.forEach((link, i) => {
            link.classList.toggle('chosen', i === chosen);
            link.setAttribute('aria-selected', String(i === chosen));
        });
        const link = shown[chosen];
        input.setAttribute('aria-activedescendant', link.id);
        link.scrollIntoView({ block: 'nearest' });
        if (link.dataset.cardBeside === 'true')
            entryCards.showBeside(link, panel);
        else
            entryCards.close();
    }

    /** Asks the server where the query leads and lists it; null if it was cancelled by a newer question (or closing). */
    async function lookUp(query: string): Promise<Outcome | null> {
        window.clearTimeout(typingTimer);
        asking?.abort();
        const controller = asking = new AbortController();
        busy.hidden = false;
        try {
            const response = await fetch(window.location.pathname + '?runner=' + encodeURIComponent(query), { signal: controller.signal });
            const outcome: Outcome = response.ok ? { list: await response.text() }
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

    /** Whether the list shows the query in the field now, which is asked first where it shows an earlier one. */
    async function isListed(): Promise<boolean> {
        const query = input.value.trim();
        if (query === '')
            return false;
        if (shownQuery === query)
            return shown.length > 0; // (Otherwise it leads nowhere, which the message says)
        const outcome = await lookUp(query);
        return outcome !== null && 'list' in outcome && input.value.trim() === query;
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
        if (await isListed())
            shown[chosen].click(); // As its link goes (see rel)
    }

    async function complete(): Promise<void> {
        if (!await isListed())
            return;
        input.value = shown[chosen].dataset.completion!;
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
    panel.addEventListener('mousemove', e => {
        const link = (e.target as Element).closest<HTMLAnchorElement>('.runner-result');
        if (link !== null)
            choose(shown.indexOf(link));
    });
    panel.addEventListener('mousedown', e => e.preventDefault());

    // Leaving it (a click elsewhere, Shift+Tab) closes it, unless the focus stays inside
    form.addEventListener('focusout', e => {
        if (!(e.relatedTarget instanceof Node && form.contains(e.relatedTarget)))
            close();
    });
})();
