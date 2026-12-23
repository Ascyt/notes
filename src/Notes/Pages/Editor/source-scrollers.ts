// How far each view of a file is scrolled, as the line of its text at the top (SourceScroller, for file-scroll-memory.ts), so that the views
// can be put at the same part of the text however each lays it out:
//
//   sourceScrollers.ofMonaco(editor, element)   the code editor, by the top of each of its lines
//   sourceScrollers.ofTextArea(field)           the simple editor, by the top of each line as the field wraps it
//   sourceScrollers.ofPreview(preview)          the rendered markdown, by its blocks, which say the line they start at (data-source-line)
//   sourceScrollers.coveredHeight()             how much of the top of the screen the parts that stay there cover: the navbar, the
//                                               breadcrumb and the toolbar (site.scss)
//
// Each view gives the tops of some lines of the text (px, in what it scrolls), in order. Between two of them the place is worked out as if the
// lines in between were of the same height.
(function () {
    // Where a line starts in what is scrolled
    interface LineTop { line: number; top: number }

    // Index of the last of the tops at or above the place (0 if it is above all of them)
    function lastAtOrBefore<T>(items: T[], isAfter: (item: T) => boolean): number {
        let low = 0;
        let high = items.length - 1;
        while (low < high) {
            const middle = Math.ceil((low + high) / 2);
            if (isAfter(items[middle]))
                high = middle - 1;
            else
                low = middle;
        }
        return low;
    }

    // The line at a place (px), and back. With nothing after the last top, the last line is taken to be as high as `lastHeight`.
    function lineAt(tops: LineTop[], top: number, lastHeight: number): number {
        const index = lastAtOrBefore(tops, item => item.top > top);
        const here = tops[index];
        const next = tops[index + 1] ?? { line: here.line + 1, top: here.top + lastHeight };
        const part = next.top > here.top ? (top - here.top) / (next.top - here.top) : 0;
        return here.line + Math.min(1, Math.max(0, part)) * (next.line - here.line);
    }

    function topOf(tops: LineTop[], line: number, lastHeight: number): number {
        const index = lastAtOrBefore(tops, item => item.line > line);
        const here = tops[index];
        const next = tops[index + 1] ?? { line: here.line + 1, top: here.top + lastHeight };
        const part = (line - here.line) / (next.line - here.line);
        return here.top + Math.min(1, Math.max(0, part)) * (next.top - here.top);
    }

    window.sourceScrollers = {
        // Measured rather than taken from the page's scroll-padding-top, which site.ts only sets once the page has loaded (until then, they
        // would stick under the navbar).
        coveredHeight: () => Array.from(document.querySelectorAll('#site-header, .sticky-breadcrumb, .toolbar'),
            part => part.getBoundingClientRect().height).reduce((sum, height) => sum + height, 0),

        ofMonaco(editor, element) {
            // Every line, as Monaco lays them out (wrapped lines are higher)
            function tops(): LineTop[] {
                const count = editor.getModel()?.getLineCount() ?? 1;
                return Array.from({ length: count }, (_, i) => ({ line: i + 1, top: editor.getTopForLineNumber(i + 1) }));
            }
            const lineHeight = () => Number(editor.getOption(monaco.editor.EditorOption.lineHeight)) || 18;
            return {
                readTopLine: () => element.hidden ? null : lineAt(tops(), editor.getScrollTop(), lineHeight()),
                writeTopLine: line => editor.setScrollTop(topOf(tops(), line, lineHeight())),
                onScroll: listener => void editor.onDidScrollChange(listener)
            };
        },

        ofTextArea(field) {
            // The tops of its lines, measured in a copy of the field that holds each line in an element of its own. Kept while the text and the
            // width stay the same.
            let measured: { text: string; width: number; tops: LineTop[]; lastHeight: number } | null = null;
            function measure(): { tops: LineTop[]; lastHeight: number } {
                if (measured && measured.text === field.value && measured.width === field.clientWidth)
                    return measured;
                const style = getComputedStyle(field);
                const copy = document.createElement('div');
                for (const property of ['fontFamily', 'fontSize', 'fontWeight', 'fontStyle', 'letterSpacing', 'wordSpacing', 'lineHeight', 'tabSize',
                    'paddingTop', 'paddingLeft', 'paddingRight', 'textIndent'] as const)
                    copy.style[property] = style[property];
                Object.assign(copy.style, {
                    position: 'absolute', visibility: 'hidden', top: '0', left: '0', boxSizing: 'border-box', border: '0',
                    width: field.clientWidth + 'px', whiteSpace: 'pre-wrap', overflowWrap: 'break-word'
                });
                const lines = field.value.split('\n').map(text => {
                    const line = document.createElement('div');
                    line.textContent = text || '​'; // (an empty line is as high as any other)
                    return line;
                });
                copy.append(...lines);
                document.body.append(copy);
                const tops = lines.map((line, i) => ({ line: i + 1, top: line.offsetTop }));
                const lastHeight = lines[lines.length - 1].offsetHeight;
                copy.remove();
                measured = { text: field.value, width: field.clientWidth, tops, lastHeight };
                return measured;
            }
            return {
                readTopLine: () => {
                    if (field.hidden)
                        return null;
                    const { tops, lastHeight } = measure();
                    return lineAt(tops, field.scrollTop, lastHeight);
                },
                writeTopLine: line => {
                    const { tops, lastHeight } = measure();
                    field.scrollTop = topOf(tops, line, lastHeight);
                },
                onScroll: listener => field.addEventListener('scroll', listener, { passive: true })
            };
        },

        ofPreview(preview) {
            const covered = window.sourceScrollers.coveredHeight;
            // The blocks in the order of the text, each where its first line is. Hidden ones have no place, and only blocks that start further
            // down the text than the one before count (one inside another starts on the same line or later). Above the first is line 1.
            function tops(): LineTop[] {
                const start = preview.getBoundingClientRect().top + window.scrollY;
                const result: LineTop[] = [{ line: 1, top: start }];
                for (const block of preview.querySelectorAll<HTMLElement>('[data-source-line]')) {
                    const rect = block.getBoundingClientRect();
                    const line = Number(block.dataset.sourceLine);
                    const last = result[result.length - 1];
                    if (rect.height === 0 || !(line > last.line))
                        continue;
                    const top = rect.top + window.scrollY;
                    if (top >= last.top)
                        result.push({ line, top });
                }
                return result;
            }
            const lastHeight = (all: LineTop[]) => Math.max(1, preview.getBoundingClientRect().bottom + window.scrollY - all[all.length - 1].top);
            return {
                readTopLine: () => {
                    const all = tops();
                    return lineAt(all, window.scrollY + covered(), lastHeight(all));
                },
                writeTopLine: line => {
                    const all = tops();
                    window.scrollTo({ top: topOf(all, line, lastHeight(all)) - covered(), behavior: 'instant' });
                },
                onScroll: listener => window.addEventListener('scroll', listener, { passive: true })
            };
        }
    };
})();
