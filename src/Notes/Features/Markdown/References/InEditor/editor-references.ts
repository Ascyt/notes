// Colors the references of a Markdown file in the code editor (docs/usage/references.md, In the editors). Which there are depends on what the
// reader may open, so it is for the server to say: the page has those of the text it opens with, and once nothing was typed for a moment, the
// text is sent for those that it has then. Until the answer is there, the colors move with the text.
//
//   editorReferences.bind(editor, { text, references, asksServer })
//        text, references: those the page came with. asksServer: whether the text may be sent (only by who may change it)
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

    window.editorReferences = {
        bind(editor, { text, references, asksServer }) {
            let decorations: string[] = [];
            let coloredText: string | null = null;
            let waiting: number | undefined;

            function color(found: ColoredReference[], inText: string): void {
                coloredText = inText;
                decorations = editor.deltaDecorations(decorations, found.map(reference => ({
                    range: shownEditor.rangeIn(editor, reference.start, reference.end),
                    options: { inlineClassName: classOf(reference), stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges }
                })));
            }

            async function update(): Promise<void> {
                const now = shownEditor.isSimple() ? undefined : shownEditor.read()?.text;
                if (now === undefined || now === coloredText)
                    return;
                const found = await findOnServer(now);
                // (If it was changed meanwhile, that is sent as well)
                if (found && shownEditor.read()?.text === now && !shownEditor.isSimple())
                    color(found, now);
            }

            function updateSoon(): void {
                window.clearTimeout(waiting);
                waiting = window.setTimeout(() => void update(), TYPING_PAUSE_MS);
            }

            const openedWith = text.replace(/\r\n?/g, '\n');
            if (editor.getModel()?.getValue(1) === openedWith)
                color(references, openedWith);
            else if (asksServer) // (a draft was restored)
                updateSoon();
            if (asksServer)
                document.addEventListener('editor-text-changed', updateSoon);
        }
    };
})();
