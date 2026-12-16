// Keeps the preview of a markdown file up to date while it is open (LivePreviews): once connected, the page says which text it shows (the
// version of it), and is sent the blocks that changed from then on, whenever the file is edited live or saved. Only the pages of logged-in
// users, who have the live connection, load this.
//
// Each block at the top of the preview comes after a marker (<!--block-->, MarkdownAssets.BlockMarker): what is sent names blocks by their
// place among them. A change { from, remove, insert, shift } puts the blocks of `insert` in place of `remove` blocks from `from` on, and moves
// the lines of the blocks after them (data-source-line, which the editor is opened at) by `shift`. What it puts in is rendered like the rest
// (markdown.ts: math, diagrams, abbreviations).
(function () {
    // (What isn't saved is shown as it is in the editor, markdown-unsaved.ts)
    if (window.unsavedHtml)
        return;
    const preview = document.getElementById('markdown-preview')!;
    const emptyFile = document.getElementById('empty-file');
    const MARKER = 'block';

    // The version of the text shown (FileVersions.Of): told again after the connection was lost, to get what changed meanwhile
    let version = Number(preview.dataset.version);

    interface Change { from: number; remove: number; insert: string[]; shift: number; version: number }

    // The nodes of each block, in order, each beginning with its marker
    function blocks(): Node[][] {
        const result: Node[][] = [];
        for (const node of preview.childNodes) {
            if (node.nodeType === Node.COMMENT_NODE && (node as Comment).data === MARKER)
                result.push([node]);
            else if (result.length > 0)
                result[result.length - 1].push(node);
        }
        return result;
    }

    const elementsOf = (nodes: Node[]) => nodes.filter((node): node is Element => node instanceof Element);

    function apply(change: Change): void {
        const current = blocks();
        const after = current[change.from + change.remove]?.[0] ?? null;

        // What goes away; its tooltips with it (Bootstrap would keep them)
        for (const block of current.slice(change.from, change.from + change.remove)) {
            for (const abbreviation of elementsOf(block).flatMap(element => [...element.querySelectorAll('abbr[title]')]))
                bootstrap.Tooltip.getInstance(abbreviation)?.dispose();
            for (const node of block)
                node.parentNode?.removeChild(node);
        }

        // What comes in. The HTML is the server's (MarkdownRenderer), which leaves nothing in it that could run a script.
        const added: Element[] = [];
        for (const html of change.insert) {
            const template = document.createElement('template');
            template.innerHTML = html;
            added.push(...elementsOf([...template.content.childNodes]));
            preview.insertBefore(document.createComment(MARKER), after);
            preview.insertBefore(template.content, after);
        }

        // The blocks after it, which stay as they were, start at other lines now
        if (change.shift !== 0) {
            for (const block of current.slice(change.from + change.remove)) {
                for (const element of elementsOf(block).flatMap(element => [element, ...element.querySelectorAll('[data-source-line]')])) {
                    if (element instanceof HTMLElement && element.dataset.sourceLine)
                        element.dataset.sourceLine = String(Number(element.dataset.sourceLine) + change.shift);
                }
            }
        }

        if (emptyFile)
            emptyFile.hidden = blocks().length > 0;
        version = change.version;
        if (added.length > 0)
            void window.markdownRendering.render(added);
    }

    live.on('previewChange', data => apply(data as Change));

    // Each time it is connected (again): what it shows, and all of it anew if the text changed meanwhile
    live.onConnected(async function () {
        try {
            const answer = await live.invoke('WatchPreview', version) as { ok: boolean; blocks?: string[]; version?: number };
            if (answer.ok && answer.blocks && answer.version !== undefined)
                apply({ from: 0, remove: blocks().length, insert: answer.blocks, shift: 0, version: answer.version });
        } catch (e) {
            console.error(e);
        }
    });
})();
