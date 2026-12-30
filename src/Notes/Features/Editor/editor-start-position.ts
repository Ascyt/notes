// Where an editor starts: the rendered view of a markdown file can lead to a place in its text (#line=…&column=…, both counted from 1,
// where a block starts; see markdown-edit-here.ts). With &textBefore=… it leads to a character inside the block instead: the rendered text of
// the block before it, which is found again in the markdown it was rendered from (up to &lastLine=…, if that is said).
//
//   editorStartPosition.read()                          the place the address asks for ({ line, column, before }), or null
//   editorStartPosition.goToInMonaco(editor, position)  puts the cursor there, in the middle of the editor
//   editorStartPosition.goToInSimple(editor, position)  the same in the simple editor
(function () {
    // How far a rendered character may be from the one before it in the markdown (the address of a link, markup), before it is taken
    // to be one that isn't written as itself (an emoji, math) and is skipped
    const MAX_MARKUP_LENGTH = 300;

    // The offset in the text of where the rendered text before the place ends: each of its characters is looked for after the one
    // before it. Spaces are left out, as rendering changes them (line breaks, several in a row).
    function offsetAfter(text: string, start: number, end: number, before: string): number {
        let offset = start;
        for (const character of before.replace(/\s+/g, '')) {
            const found = text.indexOf(character, offset);
            if (found !== -1 && found < end && found - offset <= MAX_MARKUP_LENGTH)
                offset = found + character.length;
        }
        // A place right after a space is at the start of the next word: past the markup up to that space (the end of a link), and the space
        if (/\s$/.test(before)) {
            const space = text.slice(offset, Math.min(end, offset + MAX_MARKUP_LENGTH)).search(/\s/);
            if (space !== -1)
                offset += space;
            while (offset < end && /[ \t]/.test(text[offset]))
                offset++;
        }
        return offset;
    }

    // The offset of a place in the text (line breaks as \n), and back
    function offsetOf(text: string, position: TextPlace): number {
        const lines = text.split('\n');
        const lineIndex = Math.min(position.line, lines.length) - 1;
        let offset = 0;
        for (let i = 0; i < lineIndex; i++)
            offset += lines[i].length + 1;
        return offset + Math.min(position.column - 1, lines[lineIndex].length);
    }

    function positionOf(text: string, offset: number): TextPlace {
        const lines = text.slice(0, offset).split('\n');
        return { line: lines.length, column: lines[lines.length - 1].length + 1 };
    }

    // The place to go to, with the character inside the block if the address names one
    function resolve(text: string, position: StartPlace): TextPlace {
        text = text.replace(/\r\n?/g, '\n');
        const start = offsetOf(text, position);
        const end = position.lastLine ? offsetOf(text, { line: position.lastLine, column: Infinity }) : text.length;
        return positionOf(text, position.before ? offsetAfter(text, start, end, position.before) : start);
    }

    window.editorStartPosition = {
        // The address doesn't keep it, so a reload starts where the editor usually does
        read() {
            const parameters = new URLSearchParams(window.location.hash.slice(1));
            const line = parseInt(parameters.get('line') ?? '', 10);
            const column = parseInt(parameters.get('column') ?? '', 10);
            if (Number.isNaN(line))
                return null;
            history.replaceState(history.state, '', window.location.pathname + window.location.search);
            const lastLine = parseInt(parameters.get('lastLine') ?? '', 10);
            return {
                line: Math.max(1, line), column: Number.isNaN(column) ? 1 : Math.max(1, column), before: parameters.get('textBefore') || '',
                lastLine: Number.isNaN(lastLine) ? undefined : Math.max(line, lastLine)
            };
        },

        goToInMonaco(editor, position) {
            const place = resolve(editor.getValue(), position);
            const target = { lineNumber: place.line, column: place.column };
            editor.setPosition(target); // Monaco keeps it inside the text
            editor.revealPositionInCenter(target);
            editor.focus();
        },

        goToInSimple(editor, position) {
            const offset = offsetOf(editor.getText(), resolve(editor.getText(), position));
            editor.focus();
            editor.view.dispatch({ selection: { anchor: offset }, effects: CodeMirror.EditorView.scrollIntoView(offset, { y: 'center' }) });
        }
    };
})();
