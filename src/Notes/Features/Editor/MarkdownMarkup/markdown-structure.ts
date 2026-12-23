// What is where in the text of a Markdown file, as far as the editors' buttons need it (markdown-marks.ts, markdown-lines.ts). The preview is
// rendered by the server (Markdig); this is a small reading of the same syntax, for the part of the text the cursor is in.
//
//   markdownStructure.blockAt(text, offset)       the code or math block the place is in, or null
//   markdownStructure.blocksOf(text)              all of these blocks
//   markdownStructure.outlineOf(text)             the headings and the lines (---) of the text, outside of lists and quotes
//   markdownStructure.paragraphs(text, from, to)  the pieces of text that marks can go around, from the one `from` is in to that of `to`:
//                                                 paragraphs, and each heading, list item and table row, without what is before their text
//   markdownStructure.spansIn(text, piece)        the bold, linked, … texts in such a piece
//   markdownStructure.splitLine(line)             what is before the text of a line: quote marks, indent, and its marker
//
// All places are offsets in a text whose line breaks are \n.
(function () {
    const BLOCK_START = /^(?:[ \t]|>)*(?:(?:[-*+]|\d{1,9}[.)]|\.)[ \t]+)?(?:(`{3,})[^`]*|(~{3,}).*|(\$\$)[ \t]*)$/;
    const LINE_START = /^((?:[ \t]*>)*[ \t]?)([ \t]*)(#{1,6}(?:[ \t]+|$)|(?:[-*+]|\d{1,9}[.)])(?:[ \t]+(?:\[[ xX]\](?:[ \t]+|$))?|$)|\.[ \t]+(?:\[[ xX]\](?:[ \t]+|$))?)?/;
    const DIVIDER = /^[ \t>]*(?:(?:-[ \t]*){3,}|(?:\*[ \t]*){3,}|(?:_[ \t]*){3,}|=+[ \t]*)$/;
    const AUTOLINK = /<[^\s<>][^<>\n]*>/y;
    const MATH = /\$(?![\s$])[^$\n]*(?<!\s)\$(?!\d)/y;
    const LINK_END = /\]\((?:<[^<>\n]*>|[^\s()]*(?:\([^\s()]*\)[^\s()]*)*)(?:\s+(?:"[^"]*"|'[^']*'))?\s*\)/y;
    const PUNCTUATION = /[\p{P}\p{S}]/u;

    // ---- Blocks of code and math ----

    let readText = '';
    let readBlocks: MarkdownBlock[] = [];

    // Read once per text: asked for on every move of the cursor
    function blocksOf(text: string): MarkdownBlock[] {
        if (text === readText)
            return readBlocks;
        const blocks: MarkdownBlock[] = [];
        let open: { block: MarkdownBlock; fence: string } | null = null;
        for (let from = 0; from <= text.length;) {
            const lineBreak = text.indexOf('\n', from);
            const to = lineBreak === -1 ? text.length : lineBreak;
            const line = text.slice(from, to);
            if (open) {
                // Closed by at least as many of the same characters, alone on their line
                const closing = line.replace(/^[ \t>]+/, '').trimEnd();
                if (closing.length >= open.fence.length && closing === open.fence[0].repeat(closing.length)) {
                    open.block.closing = { from, to };
                    open.block.to = to;
                    open = null;
                }
            } else {
                const match = BLOCK_START.exec(line);
                if (match) {
                    const fence = match[1] ?? match[2] ?? match[3];
                    const block: MarkdownBlock = {
                        kind: match[3] ? 'math' : 'code', from, to: text.length, opening: { from, to }, closing: null
                    };
                    blocks.push(block);
                    open = { block, fence };
                }
            }
            from = to + 1;
        }
        readText = text;
        readBlocks = blocks;
        return blocks;
    }

    const blockAt = (text: string, offset: number) => blocksOf(text).find(block => block.from <= offset && offset <= block.to) ?? null;

    // ---- Lines and paragraphs ----

    function splitLine(line: string): MarkdownLineStart {
        const [, quote, indent, marker = ''] = LINE_START.exec(line)!;
        // (The space after a quote mark belongs to it; without a quote it is indent)
        return quote.includes('>') ? { quote, indent, marker } : { quote: '', indent: quote + indent, marker };
    }

    // (Lines are counted from 0)
    function outlineOf(text: string): MarkdownOutline {
        const headings: MarkdownHeading[] = [], dividers: number[] = [];
        const blocks = blocksOf(text);
        let nextBlock = 0, from = 0;
        let paragraph: number | null = null; // the line it starts at, which === or --- below makes a heading
        let isInOther = false;               // in an item or a quote, whose text is no such paragraph
        text.split('\n').forEach(function (line, i) {
            const at = from;
            from += line.length + 1;
            while (nextBlock < blocks.length && blocks[nextBlock].to < at)
                nextBlock++;
            const isInBlock = nextBlock < blocks.length && blocks[nextBlock].from <= at;
            if (isInBlock || line.trim() === '' || /^ {0,3}:{3}/.test(line)) {
                paragraph = null;
                isInOther = false;
                return;
            }

            const { quote, indent, marker } = splitLine(line);
            const isOutermost = quote === '' && /^ {0,3}$/.test(indent);
            const underline = isOutermost && paragraph !== null ? /^ {0,3}(?:-+|(=+))[ \t]*$/.exec(line) : null;
            if (underline)
                headings.push({ line: paragraph!, level: underline[1] ? 1 : 2 });
            else if (isOutermost && DIVIDER.test(line) && !line.includes('='))
                dividers.push(i);
            else if (isOutermost && marker.startsWith('#'))
                headings.push({ line: i, level: marker.trimEnd().length });
            else {
                isInOther ||= quote !== '' || marker !== '';
                paragraph = isInOther ? null : paragraph ?? (isOutermost ? i : null);
                return;
            }
            paragraph = null;
            isInOther = false;
        });
        return { headings, dividers };
    }

    function paragraphs(text: string, from: number, to: number): TextPiece[] {
        const pieces: TextPiece[] = [];
        // From further up, where the paragraph `from` is in starts: at most up to an empty line
        let start = text.lastIndexOf('\n', from - 1) + 1;
        while (start > 0) {
            const before = text.lastIndexOf('\n', start - 2) + 1;
            if (text.slice(before, start - 1).trim() === '')
                break;
            start = before;
        }

        let isOpen = false; // whether the line may go on with the last piece
        for (let at = start; at <= text.length;) {
            const lineBreak = text.indexOf('\n', at);
            const end = lineBreak === -1 ? text.length : lineBreak;
            const line = text.slice(at, end);
            const { quote, indent, marker } = splitLine(line);
            const contentFrom = at + quote.length + indent.length + marker.length;
            const block = blockAt(text, at);
            if (block)
                isOpen = false;
            else if (contentFrom >= end || (DIVIDER.test(line)))
                isOpen = false;
            else if (isOpen && marker === '' && !line.trimStart().startsWith('|'))
                pieces[pieces.length - 1].to = end;
            else {
                pieces.push({ from: contentFrom, to: end });
                isOpen = !marker.startsWith('#') && !line.trimStart().startsWith('|');
            }
            // Past `to`, only what goes on with its paragraph is of interest
            if (end >= to && !isOpen)
                break;
            at = end + 1;
            if (at > to && pieces.length > 0 && pieces[pieces.length - 1].from > to)
                break;
        }
        return pieces.filter(piece => piece.to >= from && piece.from <= Math.max(to, from));
    }

    // ---- Marks in a paragraph ----

    // A run of the same character that may open or close marks (CommonMark's delimiter runs)
    interface Run {
        character: string;
        from: number;
        to: number;
        canOpen: boolean;
        canClose: boolean;
        length: number; // as it was written
    }

    function readRun(text: string, piece: TextPiece, from: number): Run {
        const character = text[from];
        let to = from;
        while (to < piece.to && text[to] === character)
            to++;
        const before = from > piece.from ? text[from - 1] : ' ';
        const after = to < piece.to ? text[to] : ' ';
        const isSpace = (c: string) => /\s/.test(c);
        const isLeft = !isSpace(after) && (!PUNCTUATION.test(after) || isSpace(before) || PUNCTUATION.test(before));
        const isRight = !isSpace(before) && (!PUNCTUATION.test(before) || isSpace(after) || PUNCTUATION.test(after));
        // (An underscore within a word is a part of it)
        const isUnderscore = character === '_';
        return {
            character, from, to, length: to - from,
            canOpen: isLeft && (!isUnderscore || !isRight || PUNCTUATION.test(before)),
            canClose: isRight && (!isUnderscore || !isLeft || PUNCTUATION.test(after))
        };
    }

    // How many characters of two runs make a pair of marks, and what they are; null for none
    function pairOf(opener: Run, closer: Run): { count: number; type: MarkdownSpanType } | null {
        const open = opener.to - opener.from, close = closer.to - closer.from;
        const isDouble = open >= 2 && close >= 2;
        switch (closer.character) {
            case '*':
            case '_':
                // CommonMark's rule of three: "*a**b*" is no pair of its first and second run
                if ((opener.canClose || closer.canOpen) && (opener.length + closer.length) % 3 === 0
                    && (opener.length % 3 !== 0 || closer.length % 3 !== 0))
                    return null;
                return isDouble ? { count: 2, type: 'bold' } : { count: 1, type: 'italic' };
            case '~':
                return isDouble ? { count: 2, type: 'strikethrough' } : { count: 1, type: 'subscript' };
            case '^':
                return { count: 1, type: 'superscript' };
            case '=':
                return isDouble ? { count: 2, type: 'highlight' } : null;
            default:
                return isDouble ? { count: 2, type: 'underline' } : null;
        }
    }

    // Goes through the runs from left to right: each that can close pairs up with the nearest one before it that opens the same
    function pairRuns(runs: Run[]): MarkdownSpan[] {
        const spans: MarkdownSpan[] = [];
        const openers: Run[] = [];
        for (const run of runs) {
            while (run.canClose && run.from < run.to) {
                let index = openers.length - 1;
                while (index >= 0 && !(openers[index].character === run.character && pairOf(openers[index], run)))
                    index--;
                if (index < 0)
                    break;
                const opener = openers[index];
                const { count, type } = pairOf(opener, run)!;
                spans.push({ type, openFrom: opener.to - count, openTo: opener.to, closeFrom: run.from, closeTo: run.from + count });
                // The marks next to the text are used up, and so is what was opened in between
                opener.to -= count;
                run.from += count;
                openers.length = opener.from < opener.to ? index + 1 : index;
            }
            if (run.canOpen && run.from < run.to)
                openers.push(run);
        }
        return spans;
    }

    function matchAt(pattern: RegExp, text: string, at: number, end: number): number | null {
        pattern.lastIndex = at;
        const match = pattern.exec(text);
        return match && at + match[0].length <= end ? at + match[0].length : null;
    }

    function spansIn(text: string, piece: TextPiece): MarkdownSpan[] {
        const spans: MarkdownSpan[] = [];
        const runs: Run[] = [];
        const brackets: Array<{ at: number; isImage: boolean }> = [];
        for (let at = piece.from; at < piece.to;) {
            const character = text[at];
            let end: number | null;
            if (character === '\\')
                at += 2;
            else if (character === '`') {
                // Code goes up to the next run of as many backticks; without one, they are only text
                const ticks = /`+/y;
                const afterOpening = matchAt(ticks, text, at, piece.to) ?? piece.to;
                let closeFrom = text.indexOf('`', afterOpening), closeTo = closeFrom;
                while (closeFrom !== -1 && closeFrom < piece.to) {
                    closeTo = matchAt(ticks, text, closeFrom, piece.to) ?? piece.to;
                    if (closeTo - closeFrom === afterOpening - at)
                        break;
                    closeFrom = text.indexOf('`', closeTo);
                }
                const isClosed = closeFrom !== -1 && closeFrom < piece.to;
                if (isClosed)
                    spans.push({ type: 'code', openFrom: at, openTo: afterOpening, closeFrom, closeTo });
                at = isClosed ? closeTo : afterOpening;
            } else if (character === '$' && (end = matchAt(MATH, text, at, piece.to)) !== null) {
                spans.push({ type: 'math', openFrom: at, openTo: at + 1, closeFrom: end - 1, closeTo: end });
                at = end;
            } else if (character === '<' && (end = matchAt(AUTOLINK, text, at, piece.to)) !== null)
                at = end;
            else if (character === '[') {
                brackets.push({ at, isImage: at > piece.from && text[at - 1] === '!' });
                at++;
            } else if (character === ']') {
                const bracket = brackets.pop();
                end = bracket ? matchAt(LINK_END, text, at, piece.to) : null;
                if (bracket && end !== null)
                    spans.push({
                        type: bracket.isImage ? 'image' : 'link', openFrom: bracket.isImage ? bracket.at - 1 : bracket.at, openTo: bracket.at + 1,
                        closeFrom: at, closeTo: end
                    });
                at = end ?? at + 1;
            } else if ('*_~=+^'.includes(character)) {
                const run = readRun(text, piece, at);
                runs.push(run);
                at = run.to;
            } else
                at++;
        }
        return [...spans, ...pairRuns(runs)];
    }

    window.markdownStructure = { blockAt, blocksOf, outlineOf, paragraphs, spansIn, splitLine };
})();
