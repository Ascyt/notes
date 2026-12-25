// The editor of a file that is shown (the code editor or the simple view) as a text with a selection, for what changes both in the same way:
//
//   shownEditor.isSimple()       whether it is the simple view
//   shownEditor.read()           its text (line breaks as \n) and what is selected in it (of the last cursor, where there are several); null
//                                while the code editor is still loading
//   shownEditor.apply(change)    makes the edits, as one step that Ctrl+Z takes back, selects what the change says, and focuses the editor (in the
//                                code editor, what is left to fill in is a box: markdown-boxes.ts)
//   shownEditor.focus()
//   shownEditor.rangeIn(editor, start, end)   where that part of the text (line breaks as \n) is in the code editor
(function () {
    const LF = 1; // Monaco's EndOfLinePreference
    const simpleElement = document.getElementById('simple-editor') as HTMLTextAreaElement;
    const isSimple = () => !simpleElement.hidden;

    // ---- The code editor: its places are lines and columns, and its line breaks may be \r\n ----

    interface ReadText {
        text: string;
        /** Where each line starts. */
        lineStarts: number[];
    }

    function lineStartsOf(text: string): number[] {
        const starts = [0];
        for (let at = text.indexOf('\n'); at !== -1; at = text.indexOf('\n', at + 1))
            starts.push(at + 1);
        return starts;
    }

    // Kept until the text changes: it is asked for on every move of the cursor
    let known: { model: MonacoModel; version: number; read: ReadText } | null = null;
    function textOf(model: MonacoModel): ReadText {
        const version = model.getVersionId();
        if (known?.model !== model || known.version !== version) {
            const text = model.getValue(LF);
            known = { model, version, read: { text, lineStarts: lineStartsOf(text) } };
        }
        return known.read;
    }

    function positionAt(lineStarts: number[], offset: number): MonacoPosition {
        let low = 0, high = lineStarts.length - 1;
        while (low < high) {
            const middle = Math.ceil((low + high) / 2);
            if (lineStarts[middle] > offset)
                high = middle - 1;
            else
                low = middle;
        }
        return { lineNumber: low + 1, column: offset - lineStarts[low] + 1 };
    }

    const withEdits = (text: string, from: number, to: number, edits: TextEdit[]) => {
        const parts: string[] = [];
        let at = from;
        for (const edit of edits) {
            parts.push(text.slice(at, edit.from), edit.text);
            at = edit.to;
        }
        return parts.join('') + text.slice(at, to);
    };

    function applyToMonaco(editor: MonacoCodeEditor, { edits, selection, places }: TextChange): void {
        const { text, lineStarts } = textOf(editor.getModel()!);
        const newStarts = edits.length === 0 ? lineStarts : lineStartsOf(withEdits(text, 0, text.length, edits));
        const start = positionAt(newStarts, selection.start), end = positionAt(newStarts, selection.end);
        const selected = new monaco.Selection(start.lineNumber, start.column, end.lineNumber, end.column);
        const rangeOf = (edit: TextEdit) => {
            const from = positionAt(lineStarts, edit.from), to = positionAt(lineStarts, edit.to);
            return new monaco.Range(from.lineNumber, from.column, to.lineNumber, to.column);
        };
        if (edits.length === 0)
            editor.setSelection(selected);
        else if (places)
            markdownBoxes.insert(editor, rangeOf(edits[0]), edits[0].text, places);
        else {
            editor.pushUndoStop();
            editor.executeEdits('markdown-markup', edits.map(edit => ({ range: rangeOf(edit), text: edit.text })), [selected]);
            editor.pushUndoStop();
        }
        editor.revealPosition(end);
        editor.focus();
    }

    // ---- The simple view ----

    function applyToSimple({ edits, selection }: TextChange): void {
        if (edits.length === 0) {
            simpleElement.focus({ preventScroll: true });
            simpleElement.setSelectionRange(selection.start, selection.end);
            return;
        }
        // One replacement of all from the first edit to the last, as each would be a step of its own to undo
        const from = edits[0].from, to = edits[edits.length - 1].to;
        textAreaIndent.replace(simpleElement, from, to, withEdits(simpleElement.value, from, to, edits), selection.start, selection.end);
    }

    window.shownEditor = {
        isSimple,
        read() {
            if (isSimple())
                return { text: simpleElement.value, selection: { start: simpleElement.selectionStart, end: simpleElement.selectionEnd } };
            const model = window.editor?.getModel?.(); // (until it is there, `editor` is the element with that id)
            const selection = model && window.editor!.getSelection();
            if (!model || !selection)
                return null;
            const { text, lineStarts } = textOf(model);
            return {
                text,
                selection: {
                    start: lineStarts[selection.startLineNumber - 1] + selection.startColumn - 1,
                    end: lineStarts[selection.endLineNumber - 1] + selection.endColumn - 1
                }
            };
        },
        apply(change) {
            if (isSimple())
                applyToSimple(change);
            else
                applyToMonaco(window.editor!, change);
        },
        focus() {
            if (isSimple())
                simpleElement.focus({ preventScroll: true });
            else
                window.editor?.focus();
        },
        rangeIn(editor, start, end) {
            const { lineStarts } = textOf(editor.getModel()!);
            const from = positionAt(lineStarts, start), to = positionAt(lineStarts, end);
            return new monaco.Range(from.lineNumber, from.column, to.lineNumber, to.column);
        }
    };
})();
