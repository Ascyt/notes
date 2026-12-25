// Keeps the notice of why an item doesn't follow the definition of its list (_ItemProblems.cshtml) up to date: in the editor with what is
// written there, saved or not, and in the rendered file with what the live connection tells. A click on a reason goes to its line, which the
// code editor underlines. What is wrong is for the server to find: it is sent the text, once nothing was typed for a moment.
(function () {
    const TYPING_PAUSE_MS = 500;
    const MARKER_OWNER = 'list-definition';
    const notice = document.getElementById('item-problems')!;
    const editorOptions = document.getElementById('file-editor-options');
    let waiting: number | undefined;
    let lastRequest = 0; // an answer that another request overtook doesn't count

    async function update(request: () => Promise<Response>): Promise<boolean> {
        const number = ++lastRequest;
        try {
            const response = await request();
            const html = response.ok ? await response.text() : '';
            if (number !== lastRequest || !response.ok)
                return false;
            const template = document.createElement('template');
            template.innerHTML = html;
            const current = template.content.getElementById('item-problems')!;
            // (What stays the same isn't read out again)
            if (current.innerHTML !== notice.innerHTML)
                notice.replaceChildren(...current.childNodes);
            notice.hidden = current.hidden;
            return true;
        } catch (e) {
            console.error(e);
            return false;
        }
    }

    function updateSoon(work: () => void): void {
        window.clearTimeout(waiting);
        waiting = window.setTimeout(work, TYPING_PAUSE_MS);
    }

    if (!editorOptions) {
        // The peek of an editor shows what isn't saved there, and the editor behind it has the notice
        if (window.unsavedAnswer)
            notice.hidden = true;
        else
            live.on('previewChange', () => updateSoon(() => void update(() => fetch('?fragment=item-problems'))));
        return;
    }

    // ---- In the editor ----

    const normalize = (text: string) => text.replace(/\r\n?/g, '\n');
    let checkedText = normalize((JSON.parse(editorOptions.textContent!) as { contents: string }).contents);

    function underline(): void {
        const model = window.editor?.getModel?.(); // (until it is there, `editor` is the element with that id)
        if (!model)
            return;
        monaco.editor.setModelMarkers(model, MARKER_OWNER, [...notice.querySelectorAll<HTMLElement>('[data-line]')].map(reason => {
            const line = Math.min(Number(reason.dataset.line), model.getLineCount());
            return {
                severity: 4, // monaco.MarkerSeverity.Warning
                message: reason.textContent!.trim(),
                startLineNumber: line, startColumn: 1, endLineNumber: line, endColumn: model.getLineMaxColumn(line)
            };
        }));
    }

    async function check(): Promise<void> {
        const text = shownEditor.read()?.text;
        if (text === undefined || text === checkedText)
            return;
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        const isAnswered = await update(() => fetch('?itemProblems', {
            method: 'POST',
            headers: { 'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8' },
            body: text
        }));
        if (!isAnswered)
            return;
        checkedText = text;
        underline();
    }

    document.addEventListener('code-editor-ready', underline);
    document.addEventListener('editor-text-changed', () => updateSoon(() => void check()));

    notice.addEventListener('click', function (e) {
        const reason = e.target instanceof Element ? e.target.closest<HTMLElement>('[data-line]') : null;
        if (!reason || e.ctrlKey || e.metaKey || e.shiftKey)
            return;
        e.preventDefault();
        const place = { line: Number(reason.dataset.line), column: 1, before: '' };
        if (shownEditor.isSimple())
            editorStartPosition.goToInTextArea(document.getElementById('simple-editor') as HTMLTextAreaElement, place);
        else if (window.editor?.getModel?.())
            editorStartPosition.goToInMonaco(window.editor, place);
    });
})();
