// Tab and Shift+Tab of the code editor (Monaco), for the simple editor. Each gives the change to make of a text and what is selected in it:
//
//   textIndent.indent(text, selection)       a selection over several lines: indents each of them. Otherwise puts an indent in place of the
//                                            selection (or at the cursor), up to the next tab stop.
//   textIndent.indentLines(text, selection)  an indent before each line of the selection, or before the cursor's line, wherever in it the cursor
//                                            is (a list item, see markdown-lists.ts)
//   textIndent.outdent(text, selection)      takes one indent away from the start of each line of the selection, or of the cursor's line
//
// An indent is a tab if the text is indented with tabs, otherwise spaces up to the next multiple of TAB_SIZE (as Monaco does by default).
(function () {
    const TAB_SIZE = 4;

    // Tabs if more lines start with one than with a space
    function usesTabs(text: string): boolean {
        const tabs = (text.match(/^\t/gm) || []).length;
        const spaces = (text.match(/^ /gm) || []).length;
        return tabs > spaces;
    }

    // The lines a selection touches, and where each starts. One that ends right at the start of a line doesn't take that line in (as in Monaco).
    function touchedLines(text: string, { start, end }: TextSelection): { from: number; text: string }[] {
        if (end > start && text[end - 1] === '\n')
            end--;
        let from = text.lastIndexOf('\n', start - 1) + 1;
        const lineEnd = text.indexOf('\n', end);
        return text.slice(from, lineEnd === -1 ? text.length : lineEnd).split('\n').map(function (line) {
            const touched = { from, text: line };
            from += line.length + 1;
            return touched;
        });
    }

    // How many characters of indent to take from the start of a line: a tab, or the spaces back to the tab stop before
    function outdentLength(line: string): number {
        if (line.startsWith('\t'))
            return 1;
        const spaces = line.match(/^ */)![0].length;
        return spaces === 0 ? 0 : ((spaces - 1) % TAB_SIZE) + 1;
    }

    // (Not before empty lines. The selection keeps covering the same text.)
    function indentLines(text: string, selection: TextSelection): TextChange {
        const lines = touchedLines(text, selection);
        const indent = usesTabs(text) ? '\t' : ' '.repeat(TAB_SIZE);
        const edits = lines.filter(line => line.text !== '').map(({ from }) => ({ from, to: from, text: indent }));
        return {
            edits,
            selection: {
                start: selection.start + (lines[0].text === '' ? 0 : indent.length),
                end: selection.end + edits.length * indent.length
            }
        };
    }

    window.textIndent = {
        indentLines,

        indent(text, selection) {
            const { start, end } = selection;
            if (text.slice(start, end).includes('\n'))
                return indentLines(text, selection);
            const column = start - (text.lastIndexOf('\n', start - 1) + 1);
            const indent = usesTabs(text) ? '\t' : ' '.repeat(TAB_SIZE - (column % TAB_SIZE));
            return { edits: [{ from: start, to: end, text: indent }], selection: { start: start + indent.length, end: start + indent.length } };
        },

        outdent(text, selection) {
            const lines = touchedLines(text, selection);
            const edits = lines.map(line => ({ from: line.from, to: line.from + outdentLength(line.text), text: '' })).filter(edit => edit.to > edit.from);
            // The selection moves with the text, but not past the start of its line
            const removed = edits.reduce((sum, edit) => sum + edit.to - edit.from, 0);
            const start = Math.max(lines[0].from, selection.start - outdentLength(lines[0].text));
            return { edits, selection: { start, end: Math.max(start, selection.end - removed) } };
        }
    };
})();
