// The runner (_Runner.cshtml): Space opens a field over the top of the page, Enter goes where its query leads. Where that is, the server says
// (?runner=, RunnerHandler); the page then goes there itself. Escape, or leaving the field, closes it.
(function () {
    const form = document.getElementById('runner') as HTMLFormElement;
    const input = document.getElementById('runner-input') as HTMLInputElement;
    const busy = document.getElementById('runner-busy')!;
    const message = document.getElementById('runner-message')!;
    const hint = document.getElementById('runner-hint')!;
    const texts = textsOf('runner-texts');

    // The question that is asked now, which a newer one (or closing) cancels: only the last answer counts
    let asking: AbortController | null = null;

    function showMessage(text: string | null): void {
        message.textContent = text ?? '';
        message.hidden = text === null;
    }

    function open(): void {
        form.hidden = false;
        input.focus();
        input.select();
    }

    function close(): void {
        asking?.abort();
        asking = null;
        busy.hidden = true;
        showMessage(null);
        form.hidden = true;
        if (document.activeElement === input)
            input.blur();
    }

    async function go(): Promise<void> {
        const query = input.value.trim();
        if (query === '')
            return;

        asking?.abort();
        const controller = asking = new AbortController();
        busy.hidden = false;
        showMessage(null);
        try {
            const response = await fetch(window.location.pathname + '?runner=' + encodeURIComponent(query),
                { headers: { 'Accept': 'application/json' }, signal: controller.signal });
            if (response.ok) {
                const answer = await response.json() as { address: string };
                window.location.href = answer.address;
                return;
            }
            showMessage(response.status === 404 ? texts.nothingFound : response.status === 400 ? texts.tooLong : texts.failed);
        } catch (e) {
            if (controller.signal.aborted)
                return;
            showMessage(texts.failed);
        } finally {
            if (asking === controller) {
                asking = null;
                busy.hidden = true;
            }
        }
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

    // Changing the query takes back what was said about the last one
    input.addEventListener('input', () => showMessage(null));

    input.addEventListener('keydown', e => {
        if (e.key === 'Escape') {
            e.preventDefault();
            close();
        }
    });

    // Leaving it (a click elsewhere, Tab) closes it, unless the focus stays inside
    form.addEventListener('focusout', e => {
        if (!(e.relatedTarget instanceof Node && form.contains(e.relatedTarget)))
            close();
    });
})();
