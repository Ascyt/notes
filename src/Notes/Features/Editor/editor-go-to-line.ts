// Ctrl+G in the code editor, in place of Monaco's own, as in the JetBrains IDEs: a field at the top of the editor that takes
//
//   42      line 42            42:7    line 42, column 7
//   +5      5 lines down       -5      5 lines up (from the cursor's line; also with :column)
//
// While it is typed, the editor shows that line; Enter puts the cursor there, Escape (or leaving the field) goes back to where it was. While
// the field starts with + or -, the line numbers are counted from the cursor's line (+1, +2, … below it, -1, -2, … above it).
//
//   editorGoToLine.bind(editor, texts)   texts: goToLine (the field, read out), goToLineHint (shown while it is empty)
(function () {
    const PLACE = /^([+-]?)(\d+)(?::(\d+))?$/;

    window.editorGoToLine = {
        bind(editor, texts) {
            const field = document.createElement('input');
            field.type = 'text';
            field.className = 'form-control form-control-sm editor-go-to-line';
            field.placeholder = texts.goToLineHint;
            field.setAttribute('aria-label', texts.goToLine);
            field.autocomplete = 'off';
            field.spellcheck = false;
            const widget: MonacoOverlayWidget = {
                getId: () => 'notes.goToLine',
                getDomNode: () => field,
                getPosition: () => ({ preference: monaco.editor.OverlayWidgetPositionPreference.TOP_CENTER })
            };

            // Where the cursor and the view were when the field was opened, to go back to
            let start: { position: MonacoPosition; scrollTop: number } | null = null;

            // The place the field names, inside the text; null if it names none
            function target(): MonacoPosition | null {
                const match = PLACE.exec(field.value.trim());
                if (!match || start === null)
                    return null;
                const [, sign, number, column] = match;
                const line = sign === '' ? Number(number) : start.position.lineNumber + (sign === '+' ? 1 : -1) * Number(number);
                const lineCount = editor.getModel()!.getLineCount();
                return { lineNumber: Math.min(Math.max(1, line), lineCount), column: column ? Math.max(1, Number(column)) : 1 };
            }

            // Counted from the cursor's line while the field asks for a number of lines, otherwise as they are
            function showLineNumbers(): void {
                const base = start?.position.lineNumber;
                if (base !== undefined && /^\s*[+-]/.test(field.value))
                    editor.updateOptions({ lineNumbers: line => line === base ? String(line) : (line > base ? '+' : '-') + Math.abs(line - base) });
                else
                    editor.updateOptions({ lineNumbers: 'on' });
            }

            function open(): void {
                if (start !== null) {
                    field.select();
                    return;
                }
                start = { position: editor.getPosition() ?? { lineNumber: 1, column: 1 }, scrollTop: editor.getScrollTop() };
                field.value = '';
                editor.addOverlayWidget(widget);
                field.focus();
            }

            function close(goTo: MonacoPosition | null): void {
                if (start === null)
                    return;
                const { position, scrollTop } = start;
                start = null;
                editor.removeOverlayWidget(widget);
                showLineNumbers();
                if (goTo) {
                    editor.setPosition(goTo); // Monaco keeps the column inside the line
                    editor.revealPositionInCenterIfOutsideViewport(goTo);
                } else {
                    editor.setPosition(position);
                    editor.setScrollTop(scrollTop);
                }
                editor.focus();
            }

            field.addEventListener('input', function () {
                showLineNumbers();
                const place = target();
                if (place)
                    editor.revealLineInCenter(place.lineNumber);
            });
            field.addEventListener('keydown', function (e) {
                e.stopPropagation(); // the editor around it doesn't take the keys typed into the field
                if (e.key === 'Enter') {
                    e.preventDefault();
                    close(target());
                } else if (e.key === 'Escape') {
                    e.preventDefault();
                    close(null);
                }
            });
            field.addEventListener('blur', () => close(null));

            editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyG, open, 'editorTextFocus');
        }
    };
})();
