// Markup that is written as a whole into a Markdown file: links, and what the Insert menu of the editor toolbar has.
//
//   markdownInsert.link(text, selection)         puts the selection into a link, takes the link away, or goes on to its address
//   markdownInsert.insert(text, selection, what) the edits that write it, and where the cursor is then
//
// What a template has to be filled in with is a number in braces: what is selected goes to {1}, and the cursor to the first that is empty.
(function () {
    const { paragraphs, spansIn } = markdownStructure;
    const { mapOffset } = markdownMarks;

    // On lines of their own, with an empty line before them and after them: right below a paragraph, "---" would make a heading of it
    const BLOCKS: Partial<Record<MarkdownInsertion, string>> = {
        table: '| {1} | {2} |\n|---|---|\n| {3} | {4} |',
        line: '---',
        alert: '> [!NOTE]\n> {1}',
        box: ':::note\n{1}\n:::',
        math: '$$\n{1}\n$$',
        diagram: '```mermaid\nflowchart LR\n    {1}\n```',
        caption: '^^^\n![]({1})\n^^^ {2}'
    };

    // Puts the selected text into {1} (each of its lines behind what the line of the template starts with), and finds the places left to fill in
    function fillIn(template: string, selected: string): { text: string; places: number[] } {
        const prefix = /^> /.test(template) ? '> ' : '';
        const filled = selected === '' ? template : template.replace('{1}', () => selected.replaceAll('\n', '\n' + prefix));
        const parts = filled.split(/\{\d\}/);
        let at = 0;
        return { text: parts.join(''), places: parts.slice(0, -1).map(part => at += part.length) };
    }

    function insertBlock(text: string, { start, end }: TextSelection, template: string): TextChange {
        const { text: written, places } = fillIn(template, text.slice(start, end));
        const before = text.slice(0, start), after = text.slice(end);
        const gapBefore = before.trim() === '' || /\n[ \t]*\n$/.test(before) ? '' : /\n$/.test(before) ? '\n' : '\n\n';
        // (Text right below an alert would still be a part of it)
        const gapAfter = after.trim() === '' ? (places.length === 0 ? '\n\n' : '\n') : /^\n[ \t]*\n/.test(after) ? '' : /^\n/.test(after) ? '\n' : '\n\n';
        // Without anything to fill in, the text goes on below it
        const at = start + gapBefore.length + (places[0] ?? written.length + (gapAfter === '' ? 2 : gapAfter.length));
        return {
            edits: [{ from: start, to: end, text: gapBefore + written + gapAfter }],
            selection: { start: at, end: at },
            places: places.length === 0 ? undefined
                : { offsets: places.map(place => gapBefore.length + place), isFramed: false, removesWhenEmpty: false }
        };
    }

    // A definition goes to the end of the file, where it is out of the way
    function definitionAtEnd(text: string, definition: string): TextEdit {
        const gap = text === '' || text.endsWith('\n\n') ? '' : text.endsWith('\n') ? '\n' : '\n\n';
        return { from: text.length, to: text.length, text: gap + definition };
    }

    function insertFootnote(text: string, { end }: TextSelection): TextChange {
        const numbers = [...text.matchAll(/\[\^(\d{1,9})\]/g)].map(match => Number(match[1]));
        const name = `[^${Math.max(0, ...numbers) + 1}]`;
        const edits = [{ from: end, to: end, text: name }, definitionAtEnd(text, name + ': ')];
        const at = mapOffset(edits, text.length, true);
        return { edits, selection: { start: at, end: at } };
    }

    function insertAbbreviation(text: string, { start, end }: TextSelection): TextChange {
        const word = text.slice(start, end).trim();
        const edit = definitionAtEnd(text, `*[${word}]: `);
        const at = text.length + edit.text.length - (word === '' ? ']: '.length : 0);
        return {
            edits: [edit],
            selection: { start: at, end: at },
            places: word === '' ? { offsets: [at - text.length], isFramed: false, removesWhenEmpty: true } : undefined
        };
    }

    function insertInPlace(text: string, { start, end }: TextSelection): TextChange {
        const selected = text.slice(start, end).trim();
        const path = selected || './';
        const at = start + 1 + path.length;
        return {
            edits: [{ from: start, to: end, text: `<${path}:inplace>` }],
            selection: { start: at, end: at },
            places: { offsets: [at - start], isFramed: true, removesWhenEmpty: selected === '' }
        };
    }

    // On a line of its own (or several), with what is selected as its value. The name comes first, as it isn't there yet.
    function insertField(text: string, { start, end }: TextSelection, isLonger: boolean): TextChange {
        const value = text.slice(start, end).trim();
        const gapBefore = /(?:^|\n)$/.test(text.slice(0, start)) ? '' : '\n';
        const gapAfter = /^(?:\n|$)/.test(text.slice(end)) ? '' : '\n';
        const isInLines = isLonger || value.includes('\n');
        const written = isInLines ? `::\n${value}\n::` : `:: ${value}`;
        const at = start + gapBefore.length;
        return {
            edits: [{ from: start, to: end, text: gapBefore + written + gapAfter }],
            selection: { start: at, end: at },
            places: {
                offsets: [0, ...value === '' ? [':: '.length] : []].map(place => gapBefore.length + place),
                isFramed: !isInLines && gapBefore + gapAfter === '',
                removesWhenEmpty: value === ''
            }
        };
    }

    // ---- Links ----

    const looksLikeAddress = (text: string) => /^(?:https?:\/\/|mailto:|www\.|\.{0,2}\/)\S+$/i.test(text);

    function link(text: string, selection: TextSelection): TextChange {
        const { start, end } = selection;
        const piece = paragraphs(text, start, end).find(found => found.from <= start && start <= found.to);
        const existing = piece && spansIn(text, piece).find(span => span.type === 'link' && span.openFrom <= start && end <= span.closeTo
            && (start !== end || (span.openFrom < start && start < span.closeTo)));
        if (existing) {
            const address = { from: existing.closeFrom + 2, to: existing.closeTo - 1 };
            if (address.from === address.to && start < address.from)
                return { edits: [], selection: { start: address.from, end: address.from } };
            const edits = [{ from: existing.openFrom, to: existing.openTo, text: '' }, { from: existing.closeFrom, to: existing.closeTo, text: '' }];
            return { edits, selection: { start: mapOffset(edits, start, false), end: mapOffset(edits, end, false) } };
        }

        // Without a selection, the word the cursor is in
        let from = start, to = piece ? Math.min(end, piece.to) : end;
        if (start === end) {
            from -= /[\p{L}\p{M}\p{N}_]*$/u.exec(text.slice(Math.max(0, start - 1000), start))![0].length;
            to += /^[\p{L}\p{M}\p{N}_]*/u.exec(text.slice(start, start + 1000))![0].length;
            if (from === start || to === start)
                from = to = start;
        }
        while (from < to && /\s/.test(text[to - 1]))
            to--;
        const linked = text.slice(from, to);
        const isAddress = looksLikeAddress(linked);
        // The cursor goes to what is missing: the text first, unless that was selected
        const at = linked === '' || isAddress ? from + 1 : from + linked.length + '[]('.length;
        return {
            edits: [{ from, to, text: isAddress ? `[](${linked})` : `[${linked}]()` }],
            selection: { start: at, end: at },
            places: {
                offsets: linked === '' ? ['['.length, '[]('.length] : [at - from],
                isFramed: true,
                removesWhenEmpty: linked === ''
            }
        };
    }

    window.markdownInsert = {
        link,
        insert(text, selection, what) {
            switch (what) {
                case 'footnote': return insertFootnote(text, selection);
                case 'abbreviation': return insertAbbreviation(text, selection);
                case 'field': return insertField(text, selection, false);
                case 'longer-field': return insertField(text, selection, true);
                case 'in-place': return insertInPlace(text, selection);
                default: return insertBlock(text, selection, BLOCKS[what]!);
            }
        }
    };
})();
