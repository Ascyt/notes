// Where the rendered view of a markdown file starts: the editor's way to it leads to the place its cursor was at (#line=…&column=…, both
// counted from 1; see linkToPreview in editor-start-position.ts). The view then shows the block that place is in, in the middle of the
// screen. Without a place it starts where it was scrolled to when it was left (file-scroll-memory.ts), or at the top.
(function () {
    const parameters = new URLSearchParams(window.location.hash.slice(1));
    const line = parseInt(parameters.get('line') ?? '', 10);
    const column = parseInt(parameters.get('column') ?? '', 10) || 1;

    // Shown again once the images above it have loaded (which move it down), unless the page was scrolled in the meantime
    function showAgainOnceLoaded(show: () => void): void {
        const scrolledTo = window.scrollY;
        window.addEventListener('load', function () {
            if (window.scrollY === scrolledTo)
                show();
        }, { once: true });
    }

    // (What it was asked to go to: before the images are there the page may be too short for it. At once, not with the page's smooth
    // scrolling.)
    let wantedTop = 0;
    const scrollTo = (top: number) => window.scrollTo({ top, behavior: 'instant' });
    const page: Scroller = {
        read: () => window.scrollY,
        write: top => {
            wantedTop = top;
            scrollTo(top);
        },
        onScroll: listener => window.addEventListener('scroll', listener, { passive: true })
    };

    if (Number.isNaN(line)) {
        if (fileScrollMemory.track('preview', page, true))
            showAgainOnceLoaded(() => scrollTo(wantedTop));
        return;
    }
    fileScrollMemory.track('preview', page, false);
    // The address doesn't keep it, so a reload starts at the top
    history.replaceState(history.state, '', window.location.href.split('#')[0]);

    const startsBefore = (block: HTMLElement) => Number(block.dataset.sourceLine) < line
        || (Number(block.dataset.sourceLine) === line && Number(block.dataset.sourceColumn) <= column);

    // The blocks are in the order of the text, so the last one that starts before the place is the innermost one around it (or, between
    // two blocks, the one above). Hidden blocks have no place on the screen.
    const block = Array.from(document.querySelectorAll<HTMLElement>('#markdown-preview [data-source-line]'))
        .filter(candidate => candidate.getBoundingClientRect().height > 0 && startsBefore(candidate))
        .pop();
    if (!block)
        return;
    block.scrollIntoView({ block: 'center' });
    showAgainOnceLoaded(() => block.scrollIntoView({ block: 'center' }));
})();
