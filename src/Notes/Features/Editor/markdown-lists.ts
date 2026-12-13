// Enter in a list of a Markdown file goes on with the list, as in most Markdown editors:
//
//   "  - item|"     →  "  - item" and "  - |"     the same bullet and indent on the new line
//   "3. item|"      →  "4. |"                     an ordered list counts on (with the same "." or ")")
//   "- [x] done|"   →  "- [ ] |"                  a task list gets a task that isn't done yet
//   "  - |"         →  "  |"                      Enter on an empty item takes its bullet away instead, and keeps its indent
//
// Shift+Enter is a plain line break. Tab on a list item indents the whole item (one level deeper), wherever in it the cursor is, and
// Shift+Tab takes it a level back; elsewhere Tab stays what it is (in the simple view, it moves the focus on). For both editors of a file:
//   markdownLists.bindToTextArea(field)   the simple view
//   markdownLists.bindToMonaco(editor)    the code editor
(function () {
    // Indent, then the bullet or number with its delimiter, the spaces after it, and the box of a task
    const LIST_ITEM = /^(\s*)(?:([-*+])|(\d{1,9})([.)]))(\s+)(\[[ xX]\]\s+)?/;

    // What Enter does at the cursor, given the text of its line before and after it: null (a plain line break), { text } to put in place of
    // the line break, or { endsList: true, indent } to take the empty item's marker away, up to its indent
    function onEnter(before: string, after: string): EnterAction | null {
        const match = LIST_ITEM.exec(before);
        if (!match)
            return null;
        const [marker, indent, bullet, number, delimiter, spaces, task] = match;
        if ((before.slice(marker.length) + after).trim() === '')
            return { endsList: true, indent };

        const next = bullet ?? (String(Number(number) + 1) + delimiter);
        return { text: '\n' + indent + next + spaces + (task ? '[ ] ' : '') };
    }

    // Whether the line of the start of the field's selection is an item of a list
    function isInList(field: HTMLTextAreaElement): boolean {
        const text = field.value;
        const lineStart = text.lastIndexOf('\n', field.selectionStart - 1) + 1;
        const nextBreak = text.indexOf('\n', lineStart);
        return LIST_ITEM.test(text.slice(lineStart, nextBreak === -1 ? text.length : nextBreak));
    }

    window.markdownLists = {
        onEnter,
        isInList,

        bindToTextArea(field) {
            // Tab and Shift+Tab on a list item: a level deeper or back (anywhere else they move the focus, as in any field)
            field.addEventListener('keydown', function (e) {
                if (e.key !== 'Tab' || e.ctrlKey || e.altKey || e.metaKey || field.readOnly || !isInList(field))
                    return;
                e.preventDefault();
                if (e.shiftKey)
                    textAreaIndent.outdent(field);
                else
                    textAreaIndent.indentLines(field);
            });

            // Which Enter it was isn't part of the input event, so the key is remembered
            let withShift = false;
            field.addEventListener('keydown', function (e) {
                if (e.key === 'Enter')
                    withShift = e.shiftKey;
            });

            // The input, not the key: a phone's keyboard doesn't always tell which key it was, but it always says that it breaks the line
            field.addEventListener('beforeinput', function (e) {
                if (e.inputType !== 'insertLineBreak' || withShift || field.readOnly)
                    return;
                const text = field.value;
                const start = field.selectionStart, end = field.selectionEnd;
                if (text.slice(start, end).includes('\n'))
                    return;
                const lineStart = text.lastIndexOf('\n', start - 1) + 1;
                const nextBreak = text.indexOf('\n', end);
                const lineEnd = nextBreak === -1 ? text.length : nextBreak;
                const action = onEnter(text.slice(lineStart, start), text.slice(end, lineEnd));
                if (!action)
                    return;

                e.preventDefault();
                // Through the browser's own editing, so that Ctrl+Z undoes it (directly where that is gone)
                const from = action.endsList ? lineStart + action.indent.length : start;
                const insert = action.endsList ? '' : action.text;
                field.setSelectionRange(from, end);
                const done = document.execCommand && (insert === '' ? document.execCommand('delete') : document.execCommand('insertText', false,
                    insert));
                if (!done) {
                    field.setRangeText(insert, from, end, 'end');
                    field.dispatchEvent(new Event('input', { bubbles: true }));
                }
            });
        },

        bindToMonaco(editor) {
            // Tab on a list item indents its line, as Shift+Tab (Monaco's own) outdents it; anywhere else it is what Tab is in Monaco
            editor.addCommand(monaco.KeyCode.Tab, function () {
                const selection = editor.getSelection()!;
                const onListItem = editor.getSelections()!.length === 1 && selection.startLineNumber === selection.endLineNumber
                    && LIST_ITEM.test(editor.getModel()!.getLineContent(selection.startLineNumber));
                editor.trigger('keyboard', onListItem ? 'editor.action.indentLines' : 'tab', null);
            }, 'editorTextFocus && !editorReadonly && !suggestWidgetVisible && !inSnippetMode && !editorHasMultipleSelections && !editorTabMovesFocus');

            // Not while a suggestion is shown, which Enter takes; with several cursors, Enter stays as it is
            editor.addCommand(monaco.KeyCode.Enter, function () {
                const selection = editor.getSelection()!;
                const line = editor.getModel()!.getLineContent(selection.startLineNumber);
                const action = editor.getSelections()!.length === 1 && selection.startLineNumber === selection.endLineNumber
                    ? onEnter(line.slice(0, selection.startColumn - 1), line.slice(selection.endColumn - 1))
                    : null;
                if (!action) {
                    editor.trigger('keyboard', 'type', { text: '\n' }); // what Enter does otherwise, with its indent
                    return;
                }

                const lineNumber = selection.startLineNumber;
                editor.pushUndoStop();
                if (action.endsList) {
                    const column = action.indent.length + 1;
                    editor.executeEdits('markdown-lists', [{ range: new monaco.Range(lineNumber, column, lineNumber, selection.endColumn), text: '' }],
                        [new monaco.Selection(lineNumber, column, lineNumber, column)]);
                } else {
                    const column = action.text.length; // the text after the line break, plus one
                    editor.executeEdits('markdown-lists', [{ range: selection, text: action.text }],
                        [new monaco.Selection(lineNumber + 1, column, lineNumber + 1, column)]);
                }
                editor.pushUndoStop();
                editor.revealPosition(editor.getPosition()!);
            }, 'editorTextFocus && !editorReadonly && !suggestWidgetVisible && !inSnippetMode && !editorHasMultipleSelections');
        }
    };
})();
