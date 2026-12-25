// The simple editor of a file, made with CodeMirror: only the text, without what the code editor has around it, as that is awkward on a phone. It
// is made in #simple-editor when this script runs, and is empty until the page gives it the text (FileView.ts). Places are offsets in the
// text, whose line breaks are \n.
//
//   simpleEditor.getText()
//   simpleEditor.setText(text)            what the page has as the text now. Only what differs is changed, so the cursor stays where it was
//   simpleEditor.applyRemote(operation)   a change someone else made
//   simpleEditor.apply({ edits, selection })   a change for the user, as one step that Ctrl+Z takes back; focuses the editor
//   simpleEditor.getSelection()           { start, end, isBackward }
//   simpleEditor.select(start, end)
//   simpleEditor.focus()
//   simpleEditor.addKeys(bindings)        keys that come before its own (CodeMirror's KeyBinding)
//   simpleEditor.mark(parts)              gives parts of the text classes, in place of those from before. They move along with the text
//   simpleEditor.isCursorInView(), revealCursor()
//   simpleEditor.onChange(listener)       what the user changed: called with the length of the text before it, and the changes
//   simpleEditor.onCursorMove(listener)   the cursor was moved, or something was typed
//   simpleEditor.view, .element           CodeMirror's, for where things are on the screen; and the element it is in
(function () {
    const { Annotation, Decoration, EditorState, EditorView, Prec, StateEffect, StateField, Transaction, history, insertNewline, isolateHistory,
        keymap, redo, standardKeymap, undo } = CodeMirror;
    const element = document.getElementById('simple-editor')!;
    const isReadOnly = element.dataset.readOnly === 'true';
    const changeListeners: ((lengthBefore: number, changes: EditorChange[]) => void)[] = [];
    const cursorListeners: (() => void)[] = [];

    // A change that the page made, not the user: it isn't told to the page, and Ctrl+Z doesn't take it back
    const isFromPage = Annotation.define<boolean>();
    const byPage = [isFromPage.of(true), Transaction.addToHistory.of(false)];

    const setMarks = StateEffect.define<MarkedPart[]>();
    const marks = StateField.define<CodeMirrorDecorations>({
        create: () => Decoration.none,
        update(shown, transaction) {
            shown = shown.map(transaction.changes);
            for (const effect of transaction.effects)
                if (effect.is(setMarks))
                    shown = Decoration.set(effect.value.map(part => Decoration.mark({ class: part.className }).range(part.start, part.end)), true);
            return shown;
        },
        provide: field => EditorView.decorations.from(field)
    });

    const view = new EditorView({
        parent: element,
        extensions: [
            EditorState.tabSize.of(4),
            EditorState.readOnly.of(isReadOnly),
            EditorView.editable.of(!isReadOnly),
            EditorView.lineWrapping,
            history(),
            marks,
            // Of CodeMirror's keys only those that any text field has. (Enter would indent the line as the one before, and Escape and Tab
            // are left to the page and the browser: they lead out of the editor)
            keymap.of([
                { key: 'Enter', run: insertNewline, shift: insertNewline },
                { key: 'Mod-z', run: undo, preventDefault: true },
                { key: 'Mod-y', run: redo, preventDefault: true },
                { key: 'Mod-Shift-z', run: redo, preventDefault: true },
                ...standardKeymap
            ]),
            // (A phone's keyboard helps as in any text field, which CodeMirror turns off for code)
            EditorView.contentAttributes.of({
                'aria-label': element.dataset.label ?? '', autocapitalize: 'sentences', autocorrect: 'on', ...isReadOnly ? { tabindex: '0' } : {}
            }),
            EditorView.updateListener.of(function (update) {
                const isByUser = update.docChanged && !update.transactions.some(transaction => transaction.annotation(isFromPage));
                if (isByUser) {
                    const changes: EditorChange[] = [];
                    update.changes.iterChanges((from, to, _fromNow, _toNow, inserted) =>
                        void changes.push({ rangeOffset: from, rangeLength: to - from, text: inserted.toString() }));
                    for (const listener of changeListeners)
                        listener(update.startState.doc.length, changes);
                }
                if (isByUser || update.selectionSet)
                    for (const listener of cursorListeners)
                        listener();
            })
        ]
    });

    // Kept until the text changes: it is asked for on every move of the cursor
    let known: { of: CodeMirrorText; text: string } | null = null;
    function getText(): string {
        const { doc } = view.state;
        if (known?.of !== doc)
            known = { of: doc, text: doc.toString() };
        return known.text;
    }

    function applyRemote(operation: TextOperation): void {
        const changes: { from: number; to?: number; insert?: string }[] = [];
        let at = 0;
        for (const step of operation.steps) {
            if (typeof step === 'string')
                changes.push({ from: at, insert: step });
            else {
                if (step < 0)
                    changes.push({ from: at, to: at - step });
                at += Math.abs(step);
            }
        }
        view.dispatch({ changes, annotations: byPage });
    }

    window.simpleEditor = {
        view,
        element,
        getText,
        applyRemote,
        setText(text) {
            const now = getText();
            text = text.replace(/\r\n?/g, '\n');
            if (text !== now)
                applyRemote(TextOperation.between(now, text));
        },
        apply({ edits, selection }) {
            view.dispatch({
                changes: edits.map(edit => ({ from: edit.from, to: edit.to, insert: edit.text })),
                selection: { anchor: selection.start, head: selection.end },
                scrollIntoView: true,
                annotations: isolateHistory.of('full')
            });
            view.focus();
        },
        getSelection() {
            const { from, to, anchor, head } = view.state.selection.main;
            return { start: from, end: to, isBackward: head < anchor };
        },
        select(start, end) {
            view.dispatch({ selection: { anchor: start, head: end } });
        },
        focus: () => view.focus(),
        addKeys(bindings) {
            view.dispatch({ effects: StateEffect.appendConfig.of(Prec.high(keymap.of(bindings))) });
        },
        mark(parts) {
            view.dispatch({ effects: setMarks.of(parts) });
        },
        isCursorInView() {
            const cursor = view.coordsAtPos(view.state.selection.main.head);
            const shown = view.scrollDOM.getBoundingClientRect();
            return cursor !== null && cursor.bottom > shown.top && cursor.top < shown.bottom;
        },
        revealCursor() {
            view.dispatch({ effects: EditorView.scrollIntoView(view.state.selection.main.head) });
        },
        onChange: listener => void changeListeners.push(listener),
        onCursorMove: listener => void cursorListeners.push(listener)
    };
})();
