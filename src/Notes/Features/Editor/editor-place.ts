// Where in a text the editor is to open, for the pages that show what is rendered from it: the character under the mouse, and the address of
// it (#line=…&column=…&textBefore=…), which editor-start-position.ts reads.
//
//   editorPlace.characterAt(x, y)          the place between two characters nearest to a point of the screen, or null if no character is there
//   editorPlace.textBefore(block, place)   the text of the block before it, by which the editor finds the place in the markdown
//   editorPlace.fragmentOf(start, before)  the end of the address, for a block that starts there
(function () {
    // The caret is put at the nearest place even far from any text, so this checks that the point is on the character next to it
    function isOverCharacter(node: Text, offset: number, x: number, y: number): boolean {
        const range = document.createRange();
        for (const [start, end] of [[offset - 1, offset], [offset, offset + 1]]) {
            if (start < 0 || end > node.length)
                continue;
            range.setStart(node, start);
            range.setEnd(node, end);
            for (const box of range.getClientRects())
                if (x >= box.left - 1 && x <= box.right + 1 && y >= box.top && y <= box.bottom)
                    return true;
        }
        return false;
    }

    window.editorPlace = {
        characterAt(x, y) {
            let node: Node | null | undefined;
            let offset = 0;
            if (typeof document.caretPositionFromPoint === 'function') {
                const caret = document.caretPositionFromPoint(x, y);
                if (caret)
                    ({ offsetNode: node, offset } = caret);
            } else if (typeof document.caretRangeFromPoint === 'function') {
                const caret = document.caretRangeFromPoint(x, y);
                if (caret)
                    ({ startContainer: node, startOffset: offset } = caret);
            }
            return node instanceof Text && isOverCharacter(node, offset, x, y) ? { node, offset } : null;
        },

        textBefore(block, place) {
            const range = document.createRange();
            range.setStart(block, 0);
            range.setEnd(place.node, place.offset);
            return range.toString();
        },

        fragmentOf(start, before) {
            let fragment = '#line=' + encodeURIComponent(start.line) + '&column=' + encodeURIComponent(start.column);
            if (before) {
                // (The editor doesn't count spaces, which keeps the address short)
                fragment += '&textBefore=' + encodeURIComponent(before.replace(/\s+/g, ' '));
                if (start.lastLine)
                    fragment += '&lastLine=' + encodeURIComponent(start.lastLine);
            }
            return fragment;
        }
    };
})();
