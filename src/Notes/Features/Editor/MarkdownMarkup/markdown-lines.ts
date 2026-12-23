// What whole lines of a Markdown file are (a heading, an item of a list, a quote, code), switched on and off
// (docs/usage/writing-markdown.md, On and off):
//
//   markdownLines.activeAt(text, selection)       which of them all lines of the selection are
//   markdownLines.toggle(text, selection, kind)   what switching one of them changes: the edits, and what is selected then
//
// A line has one marker at a time (of a heading or a list), which another one takes the place of; it may be in a quote besides.
(function () {
    const { blockAt, splitLine } = markdownStructure;
    const { mapOffset } = markdownMarks;

    interface Line {
        from: number;
        text: string;
        start: MarkdownLineStart;
    }

    // The lines the selection touches. One that ends right at the start of a line doesn't take that line in (as in Monaco).
    function selectedLines(text: string, { start, end }: TextSelection): Line[] {
        const last = end > start && text[end - 1] === '\n' ? end - 1 : end;
        const lines: Line[] = [];
        for (let from = text.lastIndexOf('\n', start - 1) + 1; from <= last;) {
            const lineBreak = text.indexOf('\n', from);
            const to = lineBreak === -1 ? text.length : lineBreak;
            const line = text.slice(from, to);
            lines.push({ from, text: line, start: splitLine(line) });
            from = to + 1;
        }
        return lines;
    }

    // What an empty line is doesn't count, unless there is nothing else
    function withText(lines: Line[]): Line[] {
        const written = lines.filter(line => line.text.slice(line.start.quote.length).trim() !== '');
        return written.length > 0 ? written : lines.slice(0, 1);
    }

    function kindOf({ start: { marker } }: Line): MarkdownLineKind | null {
        if (marker === '')
            return null;
        if (marker.startsWith('#'))
            return `heading-${marker.trimEnd().length}` as MarkdownLineKind;
        if (marker.includes('['))
            return 'task-list';
        return /^[\d.]/.test(marker) ? 'numbered-list' : 'bullet-list';
    }

    function activeAt(text: string, selection: TextSelection): Set<MarkdownLineKind> {
        const active = new Set<MarkdownLineKind>();
        const block = blockAt(text, selection.start);
        if (block?.kind === 'code' && selection.end <= block.to)
            active.add('code-block');
        const lines = selectedLines(text, selection);
        if (withText(lines).every(line => line.start.quote !== ''))
            active.add('quote');
        const [first, ...others] = withText(lines).map(kindOf);
        if (!block && first && others.every(kind => kind === first))
            active.add(first);
        return active;
    }

    const applied = (edits: TextEdit[], { start, end }: TextSelection): TextChange =>
        ({ edits, selection: { start: mapOffset(edits, start, true), end: mapOffset(edits, end, true) } });

    // ---- Headings and lists ----

    function markerOf(kind: MarkdownLineKind): string {
        if (kind.startsWith('heading-'))
            return '#'.repeat(Number(kind.slice('heading-'.length))) + ' ';
        // (A numbered item counts by itself)
        return kind === 'numbered-list' ? '. ' : kind === 'task-list' ? '- [ ] ' : '- ';
    }

    function toggleMarker(text: string, selection: TextSelection, kind: MarkdownLineKind): TextChange {
        const lines = withText(selectedLines(text, selection)).filter(line => !blockAt(text, line.from));
        const isOn = lines.every(line => kindOf(line) === kind);
        // (What is one already stays as it is written: with its number, or its tick)
        const edits = lines.filter(line => isOn || kindOf(line) !== kind).map(({ from: lineFrom, start: { quote, indent, marker } }) => {
            const from = lineFrom + quote.length + indent.length;
            return { from, to: from + marker.length, text: isOn ? '' : markerOf(kind) };
        });
        return applied(edits, selection);
    }

    // ---- Quotes ----

    // Also the empty lines in between, which would end the quote
    function toggleQuote(text: string, selection: TextSelection): TextChange {
        const lines = selectedLines(text, selection);
        const isOn = withText(lines).every(line => line.start.quote !== '');
        const edits = lines.map(line => {
            if (!isOn)
                return { from: line.from, to: line.from, text: line.text === '' && lines.length > 1 ? '>' : '> ' };
            const outermost = /^[ \t]*> ?/.exec(line.text)?.[0] ?? '';
            return { from: line.from, to: line.from + outermost.length, text: '' };
        }).filter(edit => edit.from < edit.to || edit.text !== '');
        return applied(edits, selection);
    }

    // ---- Code blocks ----

    function toggleCodeBlock(text: string, selection: TextSelection): TextChange {
        const block = blockAt(text, selection.start);
        if (block) {
            // The lines of its fences go, each with one line break
            const { opening, closing } = block;
            const edits: TextEdit[] = [{ from: opening.from, to: Math.min(opening.to + 1, text.length), text: '' }];
            if (closing)
                edits.push(closing.from > opening.to + 1
                    ? { from: closing.from - 1, to: closing.to, text: '' }
                    : { from: closing.from, to: closing.to, text: '' });
            return applied(edits, selection);
        }

        const lines = selectedLines(text, selection);
        const first = lines[0], last = lines[lines.length - 1];
        const prefix = first.start.quote + first.start.indent;
        const longest = Math.max(2, ...lines.flatMap(line => [...line.text.matchAll(/`+/g)].map(match => match[0].length)));
        const fence = '`'.repeat(longest + 1);
        const end = last.from + last.text.length;
        const opening = `${prefix}${fence}\n`, closing = `\n${prefix}${fence}`;
        return {
            edits: [{ from: first.from, to: first.from, text: opening }, { from: end, to: end, text: closing }],
            selection: { start: selection.start + opening.length, end: Math.min(selection.end, end) + opening.length }
        };
    }

    window.markdownLines = {
        activeAt,
        toggle(text, selection, kind) {
            if (kind === 'quote')
                return toggleQuote(text, selection);
            return kind === 'code-block' ? toggleCodeBlock(text, selection) : toggleMarker(text, selection, kind);
        }
    };
})();
