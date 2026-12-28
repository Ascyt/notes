// Enter in a list of a Markdown file goes on with the list, as in most Markdown editors:
//
//   "  - item|"     →  "  - item" and "  - |"     the same bullet and indent on the new line
//   "3. item|"      →  "4. |"                     an ordered list counts on (with the same "." or ")")
//   ". item|"       →  ". |"                     one that counts by itself does so
//   "- [x] done|"   →  "- [ ] |"                  a task list gets a task that isn't done yet
//   "  - |"         →  "  |"                      Enter on an empty item takes its bullet away instead, and keeps its indent
//
// Below an item put into the middle of an ordered list, the numbers count on, if they counted up one by one.
//
// Shift+Enter is a plain line break. Tab on a list item indents the whole item (one level deeper), wherever in it the cursor is, and
// Shift+Tab takes it a level back; elsewhere Tab stays what it is (in the simple editor, it moves the focus on). For both editors of a file:
//   markdownLists.bindToSimple(editor)    the simple editor
//   markdownLists.bindToMonaco(editor)    the code editor
(function () {
    // Indent, then the bullet (also the dot that counts by itself) or number with its delimiter, the spaces after it, and the box of a task
    const LIST_ITEM = /^(\s*)(?:([-*+]|\.(?=\s))|(\d{1,9})([.)]))(\s+)(\[[ xX]\]\s+)?/;

    // Text right below an item is still a part of it, but these aren't
    const ENDS_LIST = /^\s*(?:#{1,6}\s|`{3}|~{3}|:{3}|(?:-{3,}|\*{3,}|_{3,})\s*$)/;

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
        return {
            text: '\n' + indent + next + spaces + (task ? '[ ] ' : ''),
            numbered: bullet ? null : { indent, number: Number(number) + 1, delimiter }
        };
    }

    // What changes in the lines below when an item with a number is put in: the items after it count on, if they did before. Where a number gets
    // longer, what is in its item moves in by one, as it would no longer be a part of it.
    function countOn(lineBelow: (index: number) => string | null, { indent, number, delimiter }: NumberedItem): LineEdit[] {
        const edits: LineEdit[] = [];
        const isLonger = (n: number) => String(n).length > String(n - 1).length;
        let last = number, isAfterBlank = false;
        for (let line = 0, text = lineBelow(0); text !== null; text = lineBelow(++line)) {
            if (text.trim() === '') {
                isAfterBlank = true;
                continue;
            }
            const match = LIST_ITEM.exec(text);
            if (match && match[1] === indent) {
                if (Number(match[3]) !== last || match[4] !== delimiter)
                    break;
                last++;
                edits.push({ line, from: indent.length, to: indent.length + match[3].length, text: String(last) });
            } else if (/^\s/.test(text.slice(indent.length)) && text.startsWith(indent)) {
                if (isLonger(last) && text[indent.length] === ' ')
                    edits.push({ line, from: indent.length, to: indent.length, text: ' ' });
            } else if (isAfterBlank || match || ENDS_LIST.test(text))
                break;
            isAfterBlank = false;
        }
        return edits;
    }

    // Whether the line of the place is an item of a list
    function isInList(text: string, offset: number): boolean {
        const lineStart = text.lastIndexOf('\n', offset - 1) + 1;
        const nextBreak = text.indexOf('\n', lineStart);
        return LIST_ITEM.test(text.slice(lineStart, nextBreak === -1 ? text.length : nextBreak));
    }

    // Tab on a list item indents its line, as Shift+Tab (Monaco's own) outdents it; anywhere else it is what Tab is in Monaco
    function onTabInMonaco(editor: MonacoCodeEditor): void {
        const selection = editor.getSelection()!;
        const onListItem = editor.getSelections()!.length === 1 && selection.startLineNumber === selection.endLineNumber
            && LIST_ITEM.test(editor.getModel()!.getLineContent(selection.startLineNumber));
        editor.trigger('keyboard', onListItem ? 'editor.action.indentLines' : 'tab', null);
    }

    window.markdownLists = {
        onEnter,
        isInList,
        onTabInMonaco,

        bindToSimple(editor) {
            // A level deeper or back. (Anywhere else Tab moves the focus, as in any text field)
            function indentItem(change: (text: string, selection: TextSelection) => TextChange): boolean {
                const text = editor.getText(), selection = editor.getSelection();
                if (!isInList(text, selection.start))
                    return false;
                editor.apply(change(text, selection));
                return true;
            }

            function goOnWithList(): boolean {
                const text = editor.getText();
                const { start, end } = editor.getSelection();
                if (text.slice(start, end).includes('\n'))
                    return false;
                const lineStart = text.lastIndexOf('\n', start - 1) + 1;
                const nextBreak = text.indexOf('\n', end);
                const action = onEnter(text.slice(lineStart, start), text.slice(end, nextBreak === -1 ? text.length : nextBreak));
                if (!action)
                    return false;
                if (action.endsList) {
                    const at = lineStart + action.indent.length;
                    editor.apply({ edits: [{ from: at, to: end, text: '' }], selection: { start: at, end: at } });
                    return true;
                }

                const below = nextBreak === -1 ? [] : text.slice(nextBreak + 1).split('\n');
                const edits: TextEdit[] = [{ from: start, to: end, text: action.text }];
                let line = 0, lineFrom = nextBreak + 1;
                for (const edit of action.numbered ? countOn(i => below[i] ?? null, action.numbered) : []) {
                    for (; line < edit.line; line++)
                        lineFrom += below[line].length + 1;
                    edits.push({ from: lineFrom + edit.from, to: lineFrom + edit.to, text: edit.text });
                }
                const cursor = start + action.text.length;
                editor.apply({ edits, selection: { start: cursor, end: cursor } });
                return true;
            }

            // (Shift+Enter isn't one of them, so it stays a plain line break. A phone's keyboard that doesn't tell the key is seen to by CodeMirror)
            editor.addKeys([
                { key: 'Enter', run: goOnWithList },
                { key: 'Tab', run: () => indentItem(textIndent.indentLines), shift: () => indentItem(textIndent.outdent) }
            ]);
        },

        bindToMonaco(editor) {
            editor.addCommand(monaco.KeyCode.Tab, () => onTabInMonaco(editor), 'editorTextFocus && !editorReadonly && !suggestWidgetVisible && !inSnippetMode && !editorHasMultipleSelections && !editorTabMovesFocus');

            // Not while a suggestion is selected that Enter takes; with several cursors, Enter stays as it is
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
                    const model = editor.getModel()!;
                    const firstBelow = lineNumber + 1;
                    const below = action.numbered ? countOn(i => firstBelow + i <= model.getLineCount() ? model.getLineContent(firstBelow + i) : null,
                        action.numbered) : [];
                    editor.executeEdits('markdown-lists', [{ range: selection, text: action.text }, ...below.map(({ line, from, to, text }) =>
                        ({ range: new monaco.Range(firstBelow + line, from + 1, firstBelow + line, to + 1), text }))],
                        [new monaco.Selection(lineNumber + 1, column, lineNumber + 1, column)]);
                }
                editor.pushUndoStop();
                editor.revealPosition(editor.getPosition()!);
            }, 'editorTextFocus && !editorReadonly && !(suggestWidgetVisible && suggestWidgetHasFocusedSuggestion && suggestionMakesTextEdit) && !inSnippetMode && !editorHasMultipleSelections');
        }
    };
})();
