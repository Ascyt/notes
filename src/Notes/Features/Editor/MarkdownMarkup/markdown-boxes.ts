// The boxes of the code editor (docs/usage/writing-markdown.md, Boxes): marks written without any text yet have a frame around them while one
// types between them, and Tab goes on past them. Boxes can be in boxes.
//
//   markdownBoxes.bind(editor)
//   markdownBoxes.insert(editor, range, text, places)   writes the text in place of the range, with the cursor in the first of its places
//
// Going from place to place, and following them as the text changes, is done by Monaco's snippets. What is added here:
//   - the frame, which has the marks in it too (Monaco only shows the place itself)
//   - marks that are still empty when their box is left are taken away
//   - snippets go on after they were undone, or their marks switched off: Tab passes over what is left of them, and does what it does otherwise
//     if there is nothing after the cursor
//   - a place may be at the edge of what was written (the name of a field is), where text typed in it still belongs to the box
(function () {
    interface Box {
        decoration: string; // Monaco's id of the range it is in, which moves with the text
        written: string;    // what was written: still the same is empty
        removesWhenEmpty: boolean;
        isOpenAtStart: boolean; // the first place is the very start
        isOpenAtEnd: boolean;   // the last place is the very end: it goes up to the end of the line
    }

    const NOT_ON_A_LIST_OF_SUGGESTIONS = 'editorTextFocus && inSnippetMode && !suggestWidgetVisible';

    let boxes: Box[] = []; // from the outside in
    let isWorking = false; // the cursor is moved from here: what it is in is looked at afterwards

    const snippetsOf = (editor: MonacoCodeEditor) => editor.getContribution<MonacoSnippetController>('snippetController2')!;

    // What has a meaning in Monaco's snippets is only text here
    const escaped = (text: string) => text.replace(/[\\$}]/g, '\\$&');

    function insert(editor: MonacoCodeEditor, range: MonacoRange, text: string, { offsets, isFramed, removesWhenEmpty }: TextPlaces): void {
        const model = editor.getModel()!;
        // (Its places are counted in the line breaks the text has)
        const eol = model.getEOL();
        const parts = [0, ...offsets].map((from, i) => escaped(text.slice(from, offsets[i] ?? text.length)).replaceAll('\n', eol));
        const snippet = parts.map((part, i) => part + (i < offsets.length ? '${' + (i + 1) + '}' : '$0')).join('');
        const written = text.replaceAll('\n', eol);
        const from = model.getOffsetAt({ lineNumber: range.startLineNumber, column: range.startColumn });

        isWorking = true;
        try {
            editor.setSelection(range);
            snippetsOf(editor).insert(snippet, { adjustWhitespace: false });
        } finally {
            isWorking = false;
        }
        const start = model.getPositionAt(from), end = model.getPositionAt(from + written.length);
        const isOpenAtStart = offsets[0] === 0, isOpenAtEnd = offsets.at(-1) === text.length;
        const { AlwaysGrowsWhenTypingAtEdges, GrowsOnlyWhenTypingBefore, GrowsOnlyWhenTypingAfter, NeverGrowsWhenTypingAtEdges }
            = monaco.editor.TrackedRangeStickiness;
        const [decoration] = editor.deltaDecorations([], [{
            range: new monaco.Range(start.lineNumber, start.column, end.lineNumber, end.column),
            options: {
                className: isFramed ? 'markdown-box' : undefined,
                stickiness: isOpenAtStart ? (isOpenAtEnd ? AlwaysGrowsWhenTypingAtEdges : GrowsOnlyWhenTypingBefore)
                    : isOpenAtEnd ? GrowsOnlyWhenTypingAfter : NeverGrowsWhenTypingAtEdges
            }
        }]);
        boxes.push({ decoration, written, removesWhenEmpty, isOpenAtStart, isOpenAtEnd });
    }

    const isBefore = (a: MonacoPosition, b: MonacoPosition) => a.lineNumber < b.lineNumber || (a.lineNumber === b.lineNumber && a.column < b.column);

    const isAt = (a: MonacoPosition, b: MonacoPosition) => a.lineNumber === b.lineNumber && a.column === b.column;

    function isCursorIn(editor: MonacoCodeEditor, box: Box, range: MonacoRange): boolean {
        const start = { lineNumber: range.startLineNumber, column: range.startColumn };
        const end = { lineNumber: range.endLineNumber, column: range.endColumn };
        // (Enter at the end goes on below it)
        const lines = (text: string) => text.split('\n').length;
        if (isAt(start, end) || (box.isOpenAtEnd && lines(editor.getModel()!.getValueInRange(range)) > lines(box.written)))
            return false;
        return editor.getSelections()!.every(function ({ startLineNumber, startColumn, endLineNumber, endColumn }) {
            const from = { lineNumber: startLineNumber, column: startColumn }, to = { lineNumber: endLineNumber, column: endColumn };
            return (isBefore(start, from) || (box.isOpenAtStart && isAt(start, from))) && (isBefore(to, end) || (box.isOpenAtEnd && isAt(to, end)));
        });
    }

    // The boxes the cursor isn't in any more go, from the inside out (all of them with isLeavingAll), and with them the marks that are still empty
    function closeLeft(editor: MonacoCodeEditor, isLeavingAll: boolean): void {
        const model = editor.getModel();
        if (!model || boxes.length === 0 || isWorking)
            return;
        isWorking = true;
        try {
            for (const box of [...boxes].reverse()) {
                const range = model.getDecorationRange(box.decoration);
                if (range && !isLeavingAll && isCursorIn(editor, box, range))
                    continue;
                boxes.splice(boxes.indexOf(box), 1);
                editor.deltaDecorations([box.decoration], []);
                // (Without a stop, so that it is undone with the marks)
                if (range && box.removesWhenEmpty && model.getValueInRange(range) === box.written)
                    editor.executeEdits('markdown-boxes', [{ range, text: '' }]);
            }
            if (boxes.length === 0 && snippetsOf(editor).isInSnippet())
                snippetsOf(editor).cancel();
        } finally {
            isWorking = false;
        }
    }

    // Tab: to the next place after the cursor, or past the box
    function goOn(editor: MonacoCodeEditor): void {
        const before = editor.getSelection()!;
        const start = { lineNumber: before.positionLineNumber, column: before.positionColumn };
        let hasMoved = false;
        isWorking = true;
        try {
            // (Some of its places may be where the cursor is already, or behind it)
            while (!hasMoved && snippetsOf(editor).isInSnippet()) {
                snippetsOf(editor).next();
                hasMoved = isBefore(start, editor.getPosition()!);
            }
            if (!hasMoved)
                editor.setSelection(before);
        } finally {
            isWorking = false;
        }
        // (A box that is open at its end is left without moving)
        const isLeaving = boxes.some(box => box.isOpenAtEnd);
        closeLeft(editor, !snippetsOf(editor).isInSnippet());
        if (!hasMoved && !isLeaving)
            markdownLists.onTabInMonaco(editor);
    }

    window.markdownBoxes = {
        insert,
        bind(editor) {
            editor.addCommand(monaco.KeyCode.Tab, () => goOn(editor), NOT_ON_A_LIST_OF_SUGGESTIONS);
            editor.addCommand(monaco.KeyCode.Escape, function () {
                closeLeft(editor, true);
                snippetsOf(editor).cancel();
            }, NOT_ON_A_LIST_OF_SUGGESTIONS);

            // Once Monaco is done with the change, as nothing may be edited while it tells of one. It ends its snippet itself if the cursor
            // leaves all of its places.
            let isChecking = false;
            const check = () => {
                if (isChecking || isWorking || boxes.length === 0)
                    return;
                isChecking = true;
                queueMicrotask(function () {
                    isChecking = false;
                    closeLeft(editor, !snippetsOf(editor).isInSnippet());
                });
            };
            editor.onDidChangeCursorSelection(check);
            editor.onDidChangeModelContent(check);
        }
    };
})();
