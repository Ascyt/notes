// Where a file was scrolled to, kept in the browser, so that it opens there again (from a link, the back button, a bookmark):
//
//   fileScrollMemory.track(view, scroller, restore)   goes to where the view was left (if restore), and keeps where it is scrolled to
//
// Each view of a file is kept on its own (the rendered markdown, the code editor, the simple editor), as each scrolls differently. A reload
// starts the file at the top again and forgets where it was, as a reload of the listing starts the selection afresh (_SelectionBar.ts).
// Only the most recently scrolled files are kept, so the storage doesn't grow without end.
(function () {
    const STORAGE_KEY = 'notes.file-scroll';
    const MAX_KEPT = 200;    // views of files
    const SAVE_DELAY = 300;  // ms after the last scroll

    // By the address of the file and the view, where it was scrolled to (px from its top) and when
    type Kept = Record<string, { top: number; at: number }>;

    const file = window.location.pathname;
    const navigation = performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming | undefined;
    const isReload = navigation !== undefined && navigation.type === 'reload';

    // The storage can throw (blocked, private mode) or hold something else: then nothing is kept
    function load(): Kept {
        try {
            const kept: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '{}');
            return kept !== null && typeof kept === 'object' ? kept as Kept : {};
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

    const keyOf = (view: string) => file + '\n' + view;

    // A reload starts at the top: what was kept of this file is forgotten, and the browser doesn't put it back where it was either
    if (isReload) {
        const kept = load();
        for (const key of Object.keys(kept).filter(key => key.startsWith(file + '\n')))
            delete kept[key];
        store(kept);
    }
    history.scrollRestoration = 'manual';

    window.fileScrollMemory = {
        track(view, scroller, restore) {
            const key = keyOf(view);
            const kept = restore && !isReload ? load()[key] : undefined;
            if (kept)
                scroller.write(kept.top);

            function save(): void {
                const kept = load();
                const top = Math.round(scroller.read());
                // At the top is where it starts anyway
                if (top <= 0)
                    delete kept[key];
                else
                    kept[key] = { top, at: Date.now() };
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
