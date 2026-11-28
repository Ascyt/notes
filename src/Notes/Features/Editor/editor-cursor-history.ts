// Back and forward through the places the cursor of the code editor was at, as in the JetBrains IDEs:
//
//   editorCursorHistory.bind(editor)
//
// Alt+Left and the mouse's back button go to the place before, Alt+Right and its forward button to the place after (the browser doesn't go
// back a page for them while the pointer is over the editor). A place is kept when the cursor jumps away from it (by at least JUMP_LINES
// lines, as with a click, Ctrl+G, a search or a long paste); moving within a few lines only moves the current place along.
(function () {
    const JUMP_LINES = 10;
    const MAX_PLACES = 50;
    const BACK_BUTTON = 3;
    const FORWARD_BUTTON = 4;

    window.editorCursorHistory = {
        bind(editor) {
            const places: MonacoPosition[] = [editor.getPosition() ?? { lineNumber: 1, column: 1 }];
            let current = 0;      // which of the places the cursor is at
            let isGoing = false;  // the cursor is moved by going back or forward, which is no jump

            editor.onDidChangeCursorPosition(function (e) {
                if (isGoing)
                    return;
                const at = places[current];
                if (Math.abs(e.position.lineNumber - at.lineNumber) < JUMP_LINES) {
                    places[current] = e.position;
                    return;
                }
                // A jump: what was ahead is dropped (as after going back in a browser), and the new place is the last one
                places.splice(current + 1, places.length, e.position);
                if (places.length > MAX_PLACES)
                    places.shift();
                current = places.length - 1;
            });

            function go(step: number): void {
                const index = current + step;
                if (index < 0 || index >= places.length)
                    return;
                current = index;
                isGoing = true;
                editor.setPosition(places[index]);
                editor.revealPositionInCenterIfOutsideViewport(places[index]);
                isGoing = false;
                editor.focus();
            }

            editor.addCommand(monaco.KeyMod.Alt | monaco.KeyCode.LeftArrow, () => go(-1), 'editorTextFocus');
            editor.addCommand(monaco.KeyMod.Alt | monaco.KeyCode.RightArrow, () => go(1), 'editorTextFocus');

            // The browser goes back or forward on these buttons, which is kept from happening over the editor
            const element = editor.getDomNode()!;
            const isSideButton = (e: MouseEvent) => e.button === BACK_BUTTON || e.button === FORWARD_BUTTON;
            element.addEventListener('mousedown', function (e) {
                if (isSideButton(e))
                    e.preventDefault();
            });
            element.addEventListener('mouseup', function (e) {
                if (!isSideButton(e))
                    return;
                e.preventDefault();
                go(e.button === BACK_BUTTON ? -1 : 1);
            });
            element.addEventListener('auxclick', function (e) {
                if (isSideButton(e))
                    e.preventDefault();
            });
        }
    };
})();
