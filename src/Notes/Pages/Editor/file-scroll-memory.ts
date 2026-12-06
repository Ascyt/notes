// Where a file was scrolled to, kept in the browser, so that it opens there again (from a link, the back button, a bookmark), in whichever of
// its views (the rendered markdown, the code editor, the simple editor):
//
//   fileScrollMemory.track(scroller, restore)   goes to where the file was left (if restore), and keeps where it is scrolled to
//
// What is kept is the line of the text at the top of the view, with the part of it scrolled past (12.5: halfway through line 12), which
// every view can find again however it lays the text out. So going from the editor to the preview and back stays at the same part of the text.
// A reload starts the file at the top again and forgets where it was, as a reload of the listing starts the selection afresh (_SelectionBar.ts).
// Only the most recently scrolled files are kept, so the storage doesn't grow without end.
(function () {
    const STORAGE_KEY = 'notes.file-scroll';
    const MAX_KEPT = 200;    // files
    const SAVE_DELAY = 300;  // ms after the last scroll

    // By the address of the file, the line at the top of the view and when it was kept
    type Kept = Record<string, { line: number; at: number }>;

    const file = window.location.pathname;
    const navigation = performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming | undefined;
    const isReload = navigation !== undefined && navigation.type === 'reload';

    // The storage can throw (blocked, private mode) or hold something else: then nothing is kept. Entries of another shape are left out.
    function load(): Kept {
        try {
            const kept: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '{}');
            if (kept === null || typeof kept !== 'object')
                return {};
            return Object.fromEntries(Object.entries(kept as Record<string, unknown>).filter(([, entry]) =>
                entry !== null && typeof entry === 'object' && typeof (entry as { line?: unknown }).line === 'number'
                && typeof (entry as { at?: unknown }).at === 'number')) as Kept;
        } catch {
            return {};
        }
    }

    function store(kept: Kept): void {
        const newest = Object.entries(kept).sort((a, b) => b[1].at - a[1].at).slice(0, MAX_KEPT);
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify(Object.fromEntries(newest)));
        } catch { }
    }

    // A reload starts at the top: what was kept of this file is forgotten, and the browser doesn't put it back where it was either
    if (isReload) {
        const kept = load();
        delete kept[file];
        store(kept);
    }
    history.scrollRestoration = 'manual';

    window.fileScrollMemory = {
        track(scroller, restore) {
            const kept = restore && !isReload ? load()[file] : undefined;
            if (kept)
                scroller.writeTopLine(kept.line);

            function save(): void {
                const topLine = scroller.readTopLine();
                // (A view that isn't shown now: the one that is says where the file is)
                if (topLine === null)
                    return;
                const kept = load();
                const line = Math.round(topLine * 100) / 100;
                // At the top is where it starts anyway
                if (line <= 1)
                    delete kept[file];
                else
                    kept[file] = { line, at: Date.now() };
                store(kept);
            }

            let timer: number | undefined;
            scroller.onScroll(function () {
                clearTimeout(timer);
                timer = window.setTimeout(save, SAVE_DELAY);
            });
            // Also what was scrolled right before leaving
            window.addEventListener('pagehide', function () {
                clearTimeout(timer);
                save();
            });
            return kept !== undefined;
        }
    };
})();
