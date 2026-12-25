// What folds in a Markdown file (docs/usage/writing-markdown.md, Folding): sections, lines (---), code blocks, boxes, longer fields and list items.
//
//   markdownFolding.rangesOf(text)   the first and the last line of each (counted from 1), the first of which stays in sight
//   markdownFolding.register()       tells the code editor, for all Markdown it shows
(function () {
    const { blocksOf, outlineOf, splitLine } = markdownStructure;
    const TAB_SIZE = 4;
    const BOX = /^ {0,3}(:{3,})[ \t]*(.*)$/;
    const FIELD = /^\p{L}[\p{L}\p{M}\p{Nd}_-]{0,63}::(?: +[^ \t]|([ \t]*$))/u;
    const FIELD_END = /^::[ \t]*$/;

    const widthOf = (indent: string) => [...indent].reduce((width, c) => c === '\t' ? width + TAB_SIZE - width % TAB_SIZE : width + 1, 0);

    // A box and the lines between its two fences. What is in none is in one around the whole text.
    interface Box {
        first: number;
        last: number;
        fence: number;
        parent: Box | null;
    }

    // The boxes, and the innermost one each line is in. One is closed by at least as many colons as it was opened with, from the outside in.
    function readBoxes(lines: string[], isCode: boolean[]): { boxes: Box[]; boxOf: Box[] } {
        const whole: Box = { first: -1, last: lines.length, fence: Infinity, parent: null };
        const boxes: Box[] = [], boxOf: Box[] = [];
        let open: Box[] = [];
        lines.forEach(function (line, i) {
            boxOf.push(open.at(-1) ?? whole);
            const match = isCode[i] ? null : BOX.exec(line);
            if (!match)
                return;
            const closed = match[2].trim() === '' ? open.findIndex(box => box.fence <= match[1].length) : -1;
            if (closed === -1) {
                const box = { first: i, last: lines.length, fence: match[1].length, parent: open.at(-1) ?? whole };
                boxes.push(box);
                open.push(box);
            } else {
                for (const box of open.slice(closed))
                    box.last = i;
                open = open.slice(0, closed);
            }
        });
        return { boxes, boxOf };
    }

    // The longer fields (docs/usage/fields.md), as boxes whose sections end with them: from a name alone on its line to a "::", with no other field
    // between. The server reads them the same way (WrittenFields.cs).
    function addFields(lines: string[], isCode: boolean[], boxes: Box[], boxOf: Box[]): void {
        let first: number | null = null;
        lines.forEach(function (line, i) {
            if (isCode[i] || boxOf[i].parent !== null)
                return;
            const field = FIELD.exec(line);
            if (field)
                first = field[1] !== undefined ? i : null;
            else if (first !== null && FIELD_END.test(line)) {
                const whole = boxOf[i];
                const box: Box = { first, last: i, fence: Infinity, parent: whole };
                boxes.push(box);
                for (let inside = first + 1; inside < i; inside++)
                    if (boxOf[inside] === whole)
                        boxOf[inside] = box;
                first = null;
            }
        });
    }

    function rangesOf(text: string): TextLines[] {
        const lines = text.split('\n');
        const isBlank = (i: number) => lines[i].trim() === '';
        // By the line they start at: where two start at the same (a code block in an item), the longer one has the other in it
        const lastOf = new Map<number, number>();
        const add = (first: number, last: number) => {
            while (last > first && isBlank(last))
                last--;
            if (last > first)
                lastOf.set(first, Math.max(last, lastOf.get(first) ?? 0));
        };

        // Which lines are in a code or math block, and the line it starts at
        const blockStart: Array<number | undefined> = [];
        const blocks = blocksOf(text);
        let from = 0, next = 0;
        lines.forEach(function (line, i) {
            while (next < blocks.length && blocks[next].to < from)
                next++;
            if (next < blocks.length && blocks[next].from <= from) {
                blockStart[i] = blocks[next].from === from ? i : blockStart[i - 1];
                if (blocks[next].to <= from + line.length)
                    add(blockStart[i]!, i);
            }
            from += line.length + 1;
        });

        const isCode = lines.map((_, i) => blockStart[i] !== undefined);
        const { boxes, boxOf } = readBoxes(lines, isCode);
        addFields(lines, isCode, boxes, boxOf);
        for (const { first, last } of boxes)
            add(first, Math.min(last, lines.length - 1));

        // Sections and lines go up to the next one that ends them in the same box, or to the end of that box
        const { headings, dividers } = outlineOf(text);
        const starts = [...headings, ...dividers.map(line => ({ line, level: null }))].sort((a, b) => a.line - b.line);
        const open = new Map<Box, typeof starts>();
        const close = (box: Box, isClosed: (level: number | null) => boolean, last: number) => {
            const inBox = open.get(box) ?? [];
            for (const start of inBox.filter(({ level }) => isClosed(level)))
                add(start.line, last);
            open.set(box, inBox.filter(({ level }) => !isClosed(level)));
        };
        for (const start of starts) {
            const box = boxOf[start.line];
            close(box, level => level === null || (start.level !== null && level >= start.level), start.line - 1);
            open.get(box)!.push(start);
        }
        for (const box of open.keys())
            close(box, () => true, box.last - 1);

        // An item goes on for as long as what is below it is further in
        const items: Array<{ line: number; width: number }> = [];
        let lastWritten = 0;
        for (let i = 0; i <= lines.length; i++) {
            if (i < lines.length && isBlank(i))
                continue;
            const isInBlock = blockStart[i] !== undefined && blockStart[i] !== i;
            if (!isInBlock) {
                const { quote, indent, marker } = splitLine(lines[i] ?? '');
                const width = i < lines.length ? widthOf(indent) : -1;
                while (items.length > 0 && items[items.length - 1].width >= width)
                    add(items.pop()!.line, lastWritten);
                if (quote === '' && marker !== '' && !marker.startsWith('#'))
                    items.push({ line: i, width });
            }
            lastWritten = i;
        }

        return [...lastOf].sort(([a], [b]) => a - b).map(([first, last]) => ({ start: first + 1, end: last + 1 }));
    }

    window.markdownFolding = {
        rangesOf,
        register() {
            monaco.languages.registerFoldingRangeProvider('markdown', { provideFoldingRanges: model => rangesOf(model.getValue(1)) });
        }
    };
})();
