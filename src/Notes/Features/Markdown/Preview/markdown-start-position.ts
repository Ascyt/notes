// Where the rendered view of a markdown file starts: at the part of the text the file was scrolled to when it was left, in this view or in
// its editor (file-scroll-memory.ts, by the line at the top), or at the top. At the section the address names, if it does
// (markdown-sections.ts), but where it was left when going back to it.
(function () {
    const scroller = sourceScrollers.ofPreview(document.getElementById('markdown-preview')!);

    // Gone to again once the images above it have loaded (which move it down), unless the page was scrolled in the meantime. (What it was
    // asked to go to: before the images are there the page may be too short for it.)
    let wantedLine: number | null = null;
    const remembering: SourceScroller = {
        readTopLine: scroller.readTopLine,
        writeTopLine: line => {
            wantedLine = line;
            scroller.writeTopLine(line);
        },
        onScroll: scroller.onScroll
    };
    const section = markdownSections.ofAddress();
    const navigation = performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming | undefined;
    const isRestored = fileScrollMemory.track(remembering, section === null || navigation?.type === 'back_forward');
    if (!isRestored && !section)
        return;
    if (!isRestored)
        markdownSections.goTo(section!);
    const scrolledTo = window.scrollY;
    window.addEventListener('load', function () {
        if (window.scrollY !== scrolledTo)
            return;
        if (isRestored && wantedLine !== null)
            scroller.writeTopLine(wantedLine);
        else if (!isRestored)
            markdownSections.goTo(section!);
    }, { once: true });
})();
