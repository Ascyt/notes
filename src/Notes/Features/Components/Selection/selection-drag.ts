// Dragging over the entries of a listing selects (or unselects) everything from where it started to where it is now (_SelectionBar.ts):
//
//   selectionDrag.bind(options)
//
// - With the mouse it starts on a row anywhere but on its link (on a media tile, the picture), without highlighting text.
// - On a touch screen a tap selects as a click does; a drag starts with a finger held still on a media tile for a moment (not on its name,
//   which opens the peek then, peek.ts), and the page then
//   doesn't scroll with the finger.
// - While it goes on, the page scrolls by itself when the pointer is near the top or bottom of the window, the faster the closer.
// The rows from the start to where the pointer is get what the start row didn't have; rows it leaves again go back to how they were. The
// change is sent once the button or finger is released.
(function () {
    const ROWS = '.entry-row, .redirect-row';
    const HOLD_MS = 450;          // how long a finger rests on a media tile before it drags
    const HOLD_TOLERANCE = 10;    // px a resting finger may move (more is scrolling)
    const EDGE = 64;              // px from the top or bottom of the window in which the page scrolls by itself
    const MAX_SCROLL = 24;        // px per frame at the very edge

    // Where a drag over the rows is, and how the rows were before it
    interface Drag {
        start: number;
        current: number;
        select: boolean;
        initial: boolean[];
    }

    window.selectionDrag = {
        bind(options) {
            const { rows } = options;
            let drag: Drag | null = null;
            let hold: { timer: number; x: number; y: number } | null = null;       // a finger resting on a media tile
            let byTouch = false;
            let pointer: { x: number; y: number } | null = null;
            let scrollFrame: number | null = null;

            function show(dragged: Drag): void {
                const [from, to] = [Math.min(dragged.start, dragged.current), Math.max(dragged.start, dragged.current)];
                rows.forEach((row, i) => options.setRowChecked(row, i >= from && i <= to ? dragged.select : dragged.initial[i]));
                options.renderHeaders();
            }

            // Starts at the row; false if it doesn't (a row with a dash does what its box does instead)
            function start(row: HTMLElement): boolean {
                if (options.isDashed(row)) {
                    options.unselectInside(row);
                    return false;
                }
                const index = rows.indexOf(row);
                drag = { start: index, current: index, select: !options.isChecked(row), initial: rows.map(options.isChecked) };
                show(drag);
                return true;
            }

            function moveTo(x: number, y: number): void {
                if (drag === null)
                    return;
                pointer = { x, y };
                const element = document.elementFromPoint(x, y);
                const hovered = element ? element.closest<HTMLElement>(ROWS) : null;
                const index = hovered ? rows.indexOf(hovered) : -1;
                if (index >= 0 && index !== drag.current) {
                    drag.current = index;
                    show(drag);
                }
                keepScrolling();
            }

            // How far to scroll in a frame for a pointer at that height: up near the top, down near the bottom, nothing in between
            function scrollStep(y: number): number {
                const intoTop = EDGE - y;
                const intoBottom = y - (window.innerHeight - EDGE);
                if (intoTop > 0)
                    return -MAX_SCROLL * Math.min(intoTop, EDGE) / EDGE;
                return intoBottom > 0 ? MAX_SCROLL * Math.min(intoBottom, EDGE) / EDGE : 0;
            }

            // One frame at a time while the pointer stays near an edge; what is under it is looked at again after each step
            function keepScrolling(): void {
                if (scrollFrame !== null || pointer === null || scrollStep(pointer.y) === 0)
                    return;
                scrollFrame = requestAnimationFrame(function () {
                    scrollFrame = null;
                    if (drag === null || pointer === null)
                        return;
                    // (Instant: the page's smooth scrolling would start an animation that the next step cuts short)
                    window.scrollBy({ top: scrollStep(pointer.y), behavior: 'instant' });
                    moveTo(pointer.x, pointer.y);
                });
            }

            function finish(): void {
                if (drag === null)
                    return;
                const { select, initial } = drag;
                const changed = rows.filter((row, i) => options.isChecked(row) !== initial[i]);
                drag = null;
                pointer = null;
                if (scrollFrame !== null)
                    cancelAnimationFrame(scrollFrame);
                scrollFrame = null;
                options.change(changed, select);
            }

            // ---- The mouse ----

            document.addEventListener('mousedown', function (e) {
                if (e.button !== 0 || options.isBusy())
                    return;
                const target = e.target instanceof Element ? e.target : null;
                const row = target ? target.closest<HTMLElement>(ROWS) : null;
                // Links, boxes and the like do their own thing
                if (!row || !rows.includes(row) || target!.closest('a, input, button, label'))
                    return;
                // (Opens the editor there: _EntryGroup.ts)
                if (e.altKey && target!.closest('.item-value'))
                    return;

                e.preventDefault(); // no text highlighting (or dragging of a picture) while dragging
                void start(row);
            });

            document.addEventListener('mousemove', e => moveTo(e.clientX, e.clientY));
            document.addEventListener('mouseup', finish);

            // ---- Touch ----

            function stopHolding(): void {
                if (hold !== null)
                    clearTimeout(hold.timer);
                hold = null;
            }

            document.addEventListener('touchstart', function (e) {
                stopHolding();
                const target = e.target instanceof Element ? e.target : null;
                const row = target ? target.closest<HTMLElement>('.media-tile.entry-row') : null;
                if (e.touches.length !== 1 || options.isBusy() || !row || !rows.includes(row) || target!.closest('input, button, label, a[data-peek="hold"]'))
                    return;
                const touch = e.touches[0];
                hold = {
                    x: touch.clientX,
                    y: touch.clientY,
                    timer: window.setTimeout(function () {
                        const { x, y } = hold!;
                        hold = null;
                        byTouch = start(row);
                        if (byTouch)
                            pointer = { x, y };
                    }, HOLD_MS)
                };
            }, { passive: true });

            // Not passive: while it drags, the finger doesn't scroll the page
            document.addEventListener('touchmove', function (e) {
                const touch = e.touches[0];
                if (hold !== null && Math.hypot(touch.clientX - hold.x, touch.clientY - hold.y) > HOLD_TOLERANCE)
                    stopHolding();
                if (!byTouch)
                    return;
                e.preventDefault();
                moveTo(touch.clientX, touch.clientY);
            }, { passive: false });

            function endTouch(e: TouchEvent): void {
                stopHolding();
                if (!byTouch)
                    return;
                byTouch = false;
                e.preventDefault(); // no click (which would open the link) and no mouse events after it
                finish();
            }
            document.addEventListener('touchend', endTouch);
            document.addEventListener('touchcancel', endTouch);

            // The menu of a long press on a link would come up just as the drag starts
            document.addEventListener('contextmenu', function (e) {
                if (byTouch || hold !== null)
                    e.preventDefault();
            });
        }
    };
})();
