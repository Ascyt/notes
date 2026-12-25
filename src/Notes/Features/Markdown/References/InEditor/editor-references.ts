// Colors the references of a Markdown file in both of its editors (docs/usage/references.md, In the editors). Which there are depends on what the
// reader may open, so it is for the server to say: the page has those of the text it opens with, and once nothing was typed for a moment, the
// text is sent for those that it has then. Until the answer is there, the colors move with the text.
//
//   editorReferences.start({ text, references, asksServer })
//        text, references: those the page came with. asksServer: whether the text may be sent (only by who may change it)
//   editorReferences.bindToMonaco(editor), bindToSimple(editor)
//   editorReferences.update()     for the page, when it shows the other editor
(function () {
    const TYPING_PAUSE_MS = 500;
    const madeClasses = new Set<string>();
    let styleSheet: HTMLStyleElement | null = null;

    // Decorations take classes only: one rule for each color, made when first needed (FileView.scss takes the one for the theme)
    function classOf(reference: ColoredReference): string {
        if (!reference.isFound)
            return 'editor-reference-not-found';
        const { onLight, onDark } = reference;
        if (!onLight || !onDark)
            return 'editor-reference';
        const name = `editor-reference-${onLight.slice(1)}-${onDark.slice(1)}`;
        if (!madeClasses.has(name)) {
            madeClasses.add(name);
            styleSheet ??= document.head.appendChild(document.createElement('style'));
            styleSheet.append(`.${name} { --on-light: ${onLight}; --on-dark: ${onDark}; }\n`);
        }
        return 'editor-reference editor-reference-colored ' + name;
    }

    async function findOnServer(text: string): Promise<ColoredReference[] | null> {
        try {
            const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
            const response = await fetch('?references', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8' },
                body: text
            });
            return response.ok ? await response.json() as ColoredReference[] : null;
        } catch (e) {
            console.error(e);
            return null;
        }
    }

    // An editor, how it is colored, and the text it was colored for last
    interface ColoredEditor {
        isSimple: boolean;
        color(found: ColoredReference[]): void;
        text: string | null;
    }

    const editors: ColoredEditor[] = [];
    let known: { text: string; references: ColoredReference[] } | null = null; // the last that were found
    let asksServer = false;

    async function update(): Promise<void> {
        const editor = editors.find(editor => editor.isSimple === shownEditor.isSimple());
        const text = shownEditor.read()?.text;
        if (!editor || text === undefined || text === editor.text)
            return;
        if (known?.text !== text) {
            const found = asksServer ? await findOnServer(text) : null;
            if (!found)
                return;
            known = { text, references: found };
            // (If it was changed meanwhile, that is sent as well)
            if (editor.isSimple !== shownEditor.isSimple() || shownEditor.read()?.text !== text)
                return;
        }
        editor.text = text;
        editor.color(known.references);
    }

    let waiting: number | undefined;
    function updateSoon(): void {
        window.clearTimeout(waiting);
        waiting = window.setTimeout(() => void update(), TYPING_PAUSE_MS);
    }

    function add(isSimple: boolean, color: (found: ColoredReference[]) => void): void {
        editors.push({ isSimple, color, text: null });
        void update();
    }

    window.editorReferences = {
        start(options) {
            known = { text: options.text.replace(/\r\n?/g, '\n'), references: options.references };
            asksServer = options.asksServer;
            if (asksServer)
                document.addEventListener('editor-text-changed', updateSoon);
        },
        bindToMonaco(editor) {
            let decorations: string[] = [];
            add(false, found => decorations = editor.deltaDecorations(decorations, found.map(reference => ({
                range: shownEditor.rangeIn(editor, reference.start, reference.end),
                options: { inlineClassName: classOf(reference), stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges }
            }))));
        },
        bindToSimple(editor) {
            add(true, found => editor.mark(found.map(reference => ({ start: reference.start, end: reference.end, className: classOf(reference) }))));
        },
        update: () => void update()
    };
})();
