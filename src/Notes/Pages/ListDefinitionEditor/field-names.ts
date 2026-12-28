// Where the fields are in the text of a list's definition, for keepFormerNames below. The server is what reads a definition; this only finds
// places in it, and finds nothing in a text that isn't whole yet.
//
// keepFormerNames(editor) writes "renamedFrom" into a field whose name was changed in the editor, with the name it had when the definition was
// saved last, so that the items can be changed with it. It does so once the cursor leaves the name, or when it is told to (before saving).
(function () {
    interface Part { start: number; end: number }
    interface FormerName extends Part { value: string }
    /** A part of the text, and what comes in its place: "before" and "after" around what is there now, or something else entirely. */
    interface Edit extends Part { before?: string; after?: string; instead?: string }
    interface Field {
        name: string;
        /** The name with its quotes. */
        key: Part;
        value: Part;
        /** What is in it, if it is an object: the properties, each from its name to the end of its value. */
        properties?: (Part & { name: string; value: Part })[];
    }

    const RENAMED_FROM = 'renamedFrom';

    /** The fields of the definition, or null if the text isn't valid JSON as far as they go. */
    function fieldsIn(text: string): Field[] | null {
        let at = 0;

        function skipSpace(): void {
            const space = /(?:\s|\/\/[^\r\n]*|\/\*[^]*?\*\/)*/y;
            space.lastIndex = at;
            at += space.exec(text)![0].length;
        }

        function take(character: string): boolean {
            skipSpace();
            if (text[at] !== character)
                return false;
            at++;
            return true;
        }

        function readString(): Part & { text: string } {
            skipSpace();
            const string = /"(?:[^"\\\r\n]|\\.)*"/y;
            string.lastIndex = at;
            const found = string.exec(text);
            if (!found)
                throw new SyntaxError();
            const start = at;
            at += found[0].length;
            return { start, end: at, text: JSON.parse(found[0]) as string };
        }

        // Each property is given to onProperty, which reads its value
        function readObject(onProperty: (name: Part & { text: string }) => void): void {
            if (!take('{'))
                throw new SyntaxError();
            if (take('}'))
                return;
            do {
                const name = readString();
                if (!take(':'))
                    throw new SyntaxError();
                skipSpace();
                onProperty(name);
            } while (take(','));
            if (!take('}'))
                throw new SyntaxError();
        }

        function readValue(): void {
            skipSpace();
            if (text[at] === '{') {
                readObject(readValue);
            } else if (take('[')) {
                if (take(']'))
                    return;
                do
                    readValue();
                while (take(','));
                if (!take(']'))
                    throw new SyntaxError();
            } else if (text[at] === '"') {
                readString();
            } else {
                const other = /[\w.+-]+/y;
                other.lastIndex = at;
                const found = other.exec(text);
                if (!found)
                    throw new SyntaxError();
                at += found[0].length;
            }
        }

        const fields: Field[] = [];
        try {
            readObject(function (part) {
                if (part.text !== 'fields') {
                    readValue();
                    return;
                }
                readObject(function (name) {
                    const start = at;
                    let properties: Field['properties'];
                    if (text[at] === '{') {
                        properties = [];
                        readObject(function (property) {
                            const valueStart = at;
                            readValue();
                            properties!.push({ name: property.text, start: property.start, end: at, value: { start: valueStart, end: at } });
                        });
                    } else {
                        readValue();
                    }
                    fields.push({ name: name.text, key: { start: name.start, end: name.end }, value: { start, end: at }, properties });
                });
            });
        } catch {
            return null;
        }
        return fields;
    }

    function formerNameOf(field: Field, text: string): FormerName | undefined {
        const property = field.properties?.find(property => property.name === RENAMED_FROM);
        return property && { ...property.value, value: text.slice(property.value.start, property.value.end) };
    }

    function withFormerName(field: Field, text: string, name: string): Edit {
        const property = `"${RENAMED_FROM}": ${JSON.stringify(name)}`;
        const former = formerNameOf(field, text);
        if (former)
            return { start: former.start, end: former.end, instead: JSON.stringify(name) };
        // "phone": "line" is the same as "phone": { "type": "line" }
        if (!field.properties)
            return { ...field.value, before: '{ "type": ', after: `, ${property} }` };
        const last = field.properties.at(-1);
        if (!last)
            return { ...field.value, instead: `{ ${property} }` };
        // (On a line of its own, where the one before it is)
        const lineStart = text.lastIndexOf('\n', last.start - 1) + 1;
        const indent = text.slice(lineStart, last.start);
        return { ...last.value, after: ',' + (indent.trim() === '' && lineStart > 0 ? '\n' + indent : ' ') + property };
    }

    /** Takes the former name out of the field again, with the comma that goes with it. */
    function withoutFormerName(field: Field): Edit {
        const index = field.properties!.findIndex(property => property.name === RENAMED_FROM);
        const [property, before, after] = [field.properties![index], field.properties![index - 1], field.properties![index + 1]];
        return { start: before?.end ?? property.start, end: before ? property.end : after?.start ?? property.end, instead: '' };
    }

    /**
     * Where a place in the text is after the edits. What is right after a part stays after all that is there now, so that typing on there
     * doesn't end up within what was put in.
     */
    function placeAfter(edits: (Part & { before: string; text: string })[], place: number): number {
        let moved = place;
        for (const edit of edits) {
            if (place >= edit.end)
                moved += edit.text.length - (edit.end - edit.start);
            else if (place > edit.start)
                moved += Math.min(edit.before.length, edit.start + edit.text.length - place);
        }
        return moved;
    }

    window.keepFormerNames = function (editor) {
        /** A field of the saved definition: its name there, where that is in the text now, and for which name this was done already. */
        interface Tracked { original: string; decoration: string; doneFor: string }

        const model = editor.getModel()!;
        let tracked: Tracked[] = [];
        let hasChanged = false;

        function rangeOf(part: Part): MonacoRange {
            const [start, end] = [model.getPositionAt(part.start), model.getPositionAt(part.end)];
            return new monaco.Range(start.lineNumber, start.column, end.lineNumber, end.column);
        }

        const isSame = (name: string, other: string) => name.toLowerCase() === other.toLowerCase();

        function track(): void {
            const fields = fieldsIn(model.getValue()) ?? [];
            const decorations = editor.deltaDecorations(tracked.map(field => field.decoration), fields.map(field => ({
                range: rangeOf(field.key),
                options: { stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges }
            })));
            tracked = fields.map((field, index) => ({ original: field.name, decoration: decorations[index], doneFor: field.name }));
            hasChanged = false;
        }

        function apply(): void {
            if (!hasChanged)
                return;
            const text = model.getValue();
            const fields = fieldsIn(text);
            if (!fields)
                return; // (not whole yet: looked at again with the next change)
            hasChanged = false;

            const edits: Edit[] = [];
            for (const field of tracked) {
                const range = model.getDecorationRange(field.decoration);
                if (!range)
                    continue;
                // (Exactly there: where all of a field was replaced, its mark is an empty one next to another field, which isn't the same)
                const start = model.getOffsetAt({ lineNumber: range.startLineNumber, column: range.startColumn });
                const end = model.getOffsetAt({ lineNumber: range.endLineNumber, column: range.endColumn });
                const now = fields.find(other => other.key.start === start && other.key.end === end);
                // (Once for each name, so that who takes it out again isn't given it again)
                if (!now || now.name === field.doneFor)
                    continue;
                field.doneFor = now.name;
                if (isSame(now.name, field.original)) {
                    const former = formerNameOf(now, text);
                    if (former && former.value.toLowerCase() === JSON.stringify(field.original).toLowerCase())
                        edits.push(withoutFormerName(now));
                } else if (!fields.some(other => isSame(other.name, field.original))) {
                    edits.push(withFormerName(now, text, field.original));
                }
            }
            if (edits.length === 0)
                return;
            // (With the line breaks of the text, which the places are counted with)
            const texts = edits.map(edit => ({
                start: edit.start,
                end: edit.end,
                before: edit.before ?? '',
                text: (edit.instead ?? (edit.before ?? '') + text.slice(edit.start, edit.end) + (edit.after ?? '')).replace(/\r?\n/g, model.getEOL())
            }));
            // Each cursor by where it was started and where it is
            const selections = (editor.getSelections() ?? []).map(selection => [
                { lineNumber: selection.selectionStartLineNumber, column: selection.selectionStartColumn },
                { lineNumber: selection.positionLineNumber, column: selection.positionColumn }
            ].map(position => placeAfter(texts, model.getOffsetAt(position))));

            editor.pushUndoStop();
            editor.executeEdits('former-names', texts.map(edit => ({ range: rangeOf(edit), text: edit.text })), () => selections.map(function (places) {
                const [start, end] = places.map(place => model.getPositionAt(place));
                return new monaco.Selection(start.lineNumber, start.column, end.lineNumber, end.column);
            }));
            editor.pushUndoStop();
        }

        function isInName(): boolean {
            const position = editor.getPosition();
            return !!position && tracked.some(function (field) {
                const name = model.getDecorationRange(field.decoration); // (always within one line)
                return !!name && name.startLineNumber === position.lineNumber
                    && name.startColumn <= position.column && position.column <= name.endColumn;
            });
        }

        track();
        editor.onDidChangeModelContent(() => { hasChanged = true; });
        // (After the change that moved the cursor is done: a text can't be edited within that)
        editor.onDidChangeCursorPosition(() => window.setTimeout(() => {
            if (hasChanged && !isInName())
                apply();
        }));
        editor.onDidBlurEditorText(apply);
        return { apply, track };
    };
})();
