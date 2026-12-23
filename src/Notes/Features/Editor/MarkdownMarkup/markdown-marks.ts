// Marks around text in a Markdown file (**bold**, `code`, …), switched on and off (docs/usage/writing-markdown.md, On and off):
//
//   markdownMarks.activeAt(text, selection)       which of them the cursor or all of the selection is in
//   markdownMarks.toggle(text, selection, type)   what switching one of them changes: the edits, and what is selected then
//
// Neither touches an editor: the change is applied by whoever asked (_EditorToolbar.ts). All places are offsets in a text whose line breaks
// are \n.
(function () {
    const MARKS: Record<MarkdownMark, string> = {
        bold: '**', italic: '*', underline: '++', strikethrough: '~~', highlight: '==', code: '`', subscript: '~', superscript: '^'
    };

    const { paragraphs, spansIn } = markdownStructure;

    // Where a place in the text is after the edits. Text put in right at the place comes before it if `goesPast`, otherwise after it.
    function mapOffset(edits: TextEdit[], offset: number, goesPast: boolean): number {
        let shift = 0;
        for (const { from, to, text } of edits) {
            if (to < offset || (to === offset && (from < to || goesPast)))
                shift += text.length - (to - from);
            else if (from < offset)
                shift += from + text.length - offset; // (it was in what is replaced)
        }
        return offset + shift;
    }

    // Sorted, as they are made for each paragraph and each of its marks in any order
    const inOrder = (edits: TextEdit[]) => edits.sort((a, b) => a.from - b.from || a.to - b.to);

    const changeSelecting = (edits: TextEdit[], start: number, end: number): TextChange =>
        ({ edits: inOrder(edits), selection: { start: mapOffset(edits, start, false), end: mapOffset(edits, end, true) } });

    const removalOf = (span: MarkdownSpan): TextEdit[] =>
        [{ from: span.openFrom, to: span.openTo, text: '' }, { from: span.closeFrom, to: span.closeTo, text: '' }];

    // ---- Marks without text yet: **|** ----

    interface EmptyMark {
        type: MarkdownMark;
        openFrom: number;
        closeFrom: number;
    }

    // Which marks as many of a character are; the first is the innermost
    function marksOf(character: string, count: number): MarkdownMark[] {
        switch (character + count) {
            case '*1': return ['italic'];
            case '*2': return ['bold'];
            case '*3': return ['bold', 'italic'];
            case '~1': return ['subscript'];
            case '~2': return ['strikethrough'];
            case '~3': return ['strikethrough', 'subscript'];
            case '+2': return ['underline'];
            case '=2': return ['highlight'];
            case '^1': return ['superscript'];
            case '`1': return ['code'];
            default: return [];
        }
    }

    // The marks right around the cursor with nothing in them, from the inside out, also of several kinds (**==|==**)
    function emptyMarksAt(text: string, cursor: number, spans: MarkdownSpan[]): EmptyMark[] {
        // (Between "**a**" and "**b**" are marks too, but those have text)
        if (spans.some(span => span.closeTo === cursor || span.openFrom === cursor))
            return [];
        const found: EmptyMark[] = [];
        let from = cursor, to = cursor;
        while (from > 0 && to < text.length && text[from - 1] === text[to]) {
            const character = text[to];
            let count = 0;
            while (from - count > 0 && text[from - count - 1] === character && text[to + count] === character)
                count++;
            const types = marksOf(character, count);
            if (types.length === 0)
                break;
            for (const type of types) {
                const length = MARKS[type].length;
                from -= length;
                found.push({ type, openFrom: from, closeFrom: to });
                to += length;
            }
        }
        return found;
    }

    // ---- What is around the cursor or the selection ----

    interface Surroundings {
        spans: MarkdownSpan[];
        empty: EmptyMark[];
    }

    function aroundCursor(text: string, cursor: number): Surroundings {
        const spansOf = (of: string, at: number) => paragraphs(of, at, at).filter(piece => piece.from <= at && at <= piece.to)
            .flatMap(piece => spansIn(of, piece));
        const spans = spansOf(text, cursor);
        const empty = emptyMarksAt(text, cursor, spans);
        if (empty.length === 0)
            return { spans, empty };

        // Next to empty marks, those around them can't be told apart ("*some **|***"), so they are read without the empty ones
        const outermost = empty[empty.length - 1];
        const from = outermost.openFrom, to = outermost.closeFrom + MARKS[outermost.type].length;
        const back = (offset: number, isOpening: boolean) => offset < from || (offset === from && isOpening) ? offset : offset + to - from;
        return {
            empty,
            spans: spansOf(text.slice(0, from) + text.slice(to), from).map(span => ({
                type: span.type, openFrom: back(span.openFrom, true), openTo: back(span.openTo, true), closeFrom: back(span.closeFrom, false),
                closeTo: back(span.closeTo, false)
            }))
        };
    }

    const isInside = (span: MarkdownSpan, cursor: number) => span.openFrom < cursor && cursor < span.closeTo;

    // The part of the selection in each paragraph, without spaces at its ends (marks next to a space are only text)
    function selectedPieces(text: string, { start, end }: TextSelection): Array<{ piece: TextPiece; spans: MarkdownSpan[] }> {
        return paragraphs(text, start, end).flatMap(paragraph => {
            let from = Math.max(start, paragraph.from), to = Math.min(end, paragraph.to);
            while (from < to && /\s/.test(text[from]))
                from++;
            while (from < to && /\s/.test(text[to - 1]))
                to--;
            return from < to ? [{ piece: { from, to }, spans: spansIn(text, paragraph) }] : [];
        });
    }

    // The mark the whole piece is in, also if it was selected with its marks, or with others around or within them
    function spanAround(spans: MarkdownSpan[], piece: TextPiece, type: MarkdownSpanType): MarkdownSpan | undefined {
        let { from, to } = piece;
        for (let whole: MarkdownSpan | undefined; (whole = spans.find(span => span.openFrom === from && span.closeTo === to)) !== undefined;) {
            from = whole.openTo;
            to = whole.closeFrom;
        }
        return spans.find(span => span.type === type && span.openFrom <= from && to <= span.closeTo);
    }

    function activeAt(text: string, selection: TextSelection): Set<MarkdownSpanType> {
        if (selection.start === selection.end) {
            const { spans, empty } = aroundCursor(text, selection.start);
            return new Set([...empty.map(mark => mark.type), ...spans.filter(span => isInside(span, selection.start)).map(span => span.type)]);
        }
        const pieces = selectedPieces(text, selection);
        const types = new Set(pieces.flatMap(({ spans }) => spans.map(span => span.type)));
        return new Set([...types].filter(type => pieces.every(({ piece, spans }) => spanAround(spans, piece, type))));
    }

    // ---- Switching ----

    // The marks to put around a piece of text: code that has backticks in it needs more of them
    function marksAround(content: string, type: MarkdownMark): { open: string; close: string } {
        if (type !== 'code')
            return { open: MARKS[type], close: MARKS[type] };
        const longest = Math.max(0, ...[...content.matchAll(/`+/g)].map(match => match[0].length));
        const ticks = '`'.repeat(longest + 1);
        const space = content.startsWith('`') || content.endsWith('`') ? ' ' : '';
        return { open: ticks + space, close: space + ticks };
    }

    // Puts the piece between marks. It grows over what it is only partly in, as marks can't overlap, and marks of the same kind in it go.
    function putInMarks(text: string, piece: TextPiece, spans: MarkdownSpan[], type: MarkdownMark): { edits: TextEdit[]; piece: TextPiece } {
        let { from, to } = piece;
        for (let hasGrown = true; hasGrown;) {
            hasGrown = false;
            for (const span of spans) {
                const cutsStart = span.openFrom < from && from < span.closeTo && to > span.closeFrom;
                const cutsEnd = span.openFrom < to && to < span.closeTo && from < span.openTo;
                const newFrom = cutsStart || cutsEnd ? Math.min(from, span.openFrom) : from;
                const newTo = cutsStart || cutsEnd ? Math.max(to, span.closeTo) : to;
                hasGrown ||= newFrom !== from || newTo !== to;
                [from, to] = [newFrom, newTo];
            }
        }
        const removed = spans.filter(span => span.type === type && from <= span.openFrom && span.closeTo <= to).flatMap(removalOf);
        const content = inOrder([...removed]).reduceRight((rest, edit) => rest.slice(0, edit.from - from) + rest.slice(edit.to - from),
            text.slice(from, to));
        const { open, close } = marksAround(content, type);
        return { edits: [{ from, to: from, text: open }, ...removed, { from: to, to, text: close }], piece: { from, to } };
    }

    function toggleSelection(text: string, selection: TextSelection, type: MarkdownMark): TextChange {
        const pieces = selectedPieces(text, selection);
        if (pieces.length === 0)
            return { edits: [], selection };
        const around = pieces.map(({ piece, spans }) => spanAround(spans, piece, type));
        if (around.every(span => span !== undefined)) {
            // (Two pieces can't be in the same marks: each is in a paragraph of its own)
            const edits = around.flatMap(span => removalOf(span!));
            return changeSelecting(edits, pieces[0].piece.from, pieces[pieces.length - 1].piece.to);
        }
        const put = pieces.filter((_, i) => around[i] === undefined).map(({ piece, spans }) => putInMarks(text, piece, spans, type));
        const start = Math.min(pieces[0].piece.from, put[0].piece.from);
        const end = Math.max(pieces[pieces.length - 1].piece.to, put[put.length - 1].piece.to);
        return changeSelecting(put.flatMap(({ edits }) => edits), start, end);
    }

    const cursorAt = (offset: number): TextChange => ({ edits: [], selection: { start: offset, end: offset } });

    function wordAt(text: string, cursor: number): TextPiece | null {
        const before = /[\p{L}\p{M}\p{N}_]+$/u.exec(text.slice(text.lastIndexOf('\n', cursor - 1) + 1, cursor));
        const after = /^[\p{L}\p{M}\p{N}_]+/u.exec(text.slice(cursor, cursor + 1000));
        return before && after ? { from: cursor - before[0].length, to: cursor + after[0].length } : null;
    }

    function toggleAtCursor(text: string, cursor: number, type: MarkdownMark): TextChange {
        const { spans, empty } = aroundCursor(text, cursor);
        const mark = MARKS[type];

        const emptyMark = empty.find(found => found.type === type);
        if (emptyMark) {
            const edits = [emptyMark.openFrom, emptyMark.closeFrom].map(from => ({ from, to: from + mark.length, text: '' }));
            return changeSelecting(edits, cursor, cursor);
        }

        // (Innermost first: the one that starts last)
        const span = spans.filter(found => found.type === type && isInside(found, cursor)).sort((a, b) => b.openFrom - a.openFrom)[0];
        if (span) {
            // At its end, where only the closing marks of others may come before its own, the cursor goes on after it
            const inner = spans.filter(found => found.openFrom >= span.openTo && found.closeTo <= span.closeFrom)
                .sort((a, b) => a.closeFrom - b.closeFrom);
            const afterInner = inner.reduce((at, found) => at === found.closeFrom ? found.closeTo : at, cursor);
            if (cursor > span.openTo && afterInner >= span.closeFrom)
                return cursorAt(span.closeTo);
            const edits = removalOf(span);
            const at = mapOffset(edits, cursor, true);
            return { edits, selection: { start: at, end: at } };
        }

        // Right behind it, it goes on: the way back from the case above
        const justLeft = empty.length === 0 ? spans.find(found => found.type === type && found.closeTo === cursor) : undefined;
        if (justLeft)
            return cursorAt(justLeft.closeFrom);

        const word = empty.length === 0 ? wordAt(text, cursor) : null;
        if (word) {
            const { edits } = putInMarks(text, word, spans, type);
            const at = mapOffset(edits, cursor, false);
            return { edits, selection: { start: at, end: at } };
        }
        const at = cursor + mark.length;
        return {
            edits: [{ from: cursor, to: cursor, text: mark + mark }],
            selection: { start: at, end: at },
            places: { offsets: [mark.length], isFramed: true, removesWhenEmpty: true }
        };
    }

    window.markdownMarks = {
        activeAt,
        mapOffset,
        toggle: (text, selection, type) => selection.start === selection.end
            ? toggleAtCursor(text, selection.start, type)
            : toggleSelection(text, selection, type)
    };
})();
