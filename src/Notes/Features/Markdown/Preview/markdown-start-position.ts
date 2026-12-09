// Where the rendered view of a markdown file starts: at the part of the text the file was scrolled to when it was left, in this view or in
// its editor (file-scroll-memory.ts, by the line at the top), or at the top.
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
    if (!fileScrollMemory.track(remembering, true))
        return;
    const scrolledTo = window.scrollY;
    window.addEventListener('load', function () {
        if (window.scrollY === scrolledTo && wantedLine !== null)
            scroller.writeTopLine(wantedLine);
    }, { once: true });
})();
