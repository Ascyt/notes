// The peek (docs/usage/browsing.md, Peek): Shift and a click, or holding a finger, on a link marked data-peek opens its page in a dialog
// (_PeekModal.cshtml) over this one. The page in it is the usual one, in an <iframe>: everything works there as it does on its own, and its
// address, title and scripts are its own. What belongs to the page around it (navbar, footer, breadcrumb) is hidden (_Peek.scss).
//
// data-peek says how the link opens it: "hold" by both, "click" by Shift and a click only (holding it does something else already). The links
// of a Markdown file that lead to another entry open it by both, without the attribute.
//
// In the head of every page, as it is both sides: the page that has the dialog, and the page shown in it (window.isInPeek), in which another
// peek opens in place of the first.
(function () {
    const HOLD_MS = 500;
    const HOLD_TOLERANCE = 10; // px a resting finger may move (more is scrolling)
    const KEEP_SELECTION_KEY = 'notes.selection-kept'; // as _SelectionBar.ts has it

    window.isInPeek = window.frameElement?.id === 'peek-frame';

    // The window that has the dialog. What isn't saved in an editor goes through it to the page of the file that is opened from there.
    const outer: typeof window = window.isInPeek ? window.parent as typeof window : window;
    if (window.isInPeek) {
        const unsaved = outer.unsavedForPeek;
        outer.unsavedForPeek = undefined;
        if (unsaved?.pathname === window.location.pathname && unsaved.search === window.location.search)
            window.unsavedAnswer = unsaved.answer;
    }

    // ---- Opening it

    const linkOf = (target: EventTarget | null, ways: string) => target instanceof Element ? target.closest<HTMLAnchorElement>(ways) : null;

    function peekLinkOf(target: EventTarget | null, isHeld: boolean): HTMLAnchorElement | null {
        const link = linkOf(target, 'a[href]');
        if (!link || link.dataset.peek === 'hold' || (link.dataset.peek === 'click' && !isHeld))
            return link;
        const leadsToEntry = link.origin === window.location.origin && link.pathname !== window.location.pathname && !isAppAddress(link.pathname)
            && !link.hasAttribute('download') && !new URLSearchParams(link.search).has('raw');
        return leadsToEntry && link.closest('.markdown-body') ? link : null;
    }

    function open(link: HTMLAnchorElement): void {
        // From the editor of a Markdown file to the file, or to it as Markdown for elsewhere: with what isn't saved
        // (As it is now: the button that edits the text where the pointer is leads elsewhere once that moves on, while the dialog loads)
        const { href, pathname, search } = link;
        const name = link.textContent!.trim() || link.title;
        const shownAs = search === '' ? 'render' : search === '?commonMark' ? 'commonMark' : null;
        const answer = shownAs && pathname === window.location.pathname ? window.renderUnsaved?.(shownAs) : null;
        outer.unsavedForPeek = answer ? { pathname, search, answer } : undefined;
        if (window.isInPeek) {
            window.location.href = href;
            return;
        }
        void openDialog('peek', {
            // (A button of the toolbar shows the spinner itself)
            button: link.querySelector('.btn-spinner') ? link : undefined,
            prepare: dialog => show(dialog, link, { href, pathname, search, name })
        });
    }

    window.openPeek = open;

    document.addEventListener('click', function (e) {
        const link = peekLinkOf(e.target, false);
        if (!link || !e.shiftKey || e.ctrlKey || e.altKey || e.metaKey)
            return;
        e.preventDefault(); // (the browser would open a new window)
        open(link);
    });

    // The focus stays where it is (an editor), so that it can go back there
    document.addEventListener('mousedown', function (e) {
        if (e.shiftKey && peekLinkOf(e.target, false))
            e.preventDefault();
    });

    // A finger that rests on the link. What the browser does with it otherwise (its menu, the click once it is lifted) is left out then.
    let hold: { timer: number; x: number; y: number } | null = null;
    let heldLong = false;

    function stopHolding(): void {
        if (hold !== null)
            clearTimeout(hold.timer);
        hold = null;
    }

    document.addEventListener('touchstart', function (e) {
        stopHolding();
        heldLong = false;
        const link = peekLinkOf(e.target, true);
        if (e.touches.length !== 1 || !link)
            return;
        const { clientX: x, clientY: y } = e.touches[0];
        hold = {
            x, y, timer: window.setTimeout(function () {
                hold = null;
                heldLong = true;
                open(link);
            }, HOLD_MS)
        };
    }, { passive: true });
    document.addEventListener('touchmove', function (e) {
        const touch = e.touches[0];
        if (hold !== null && Math.hypot(touch.clientX - hold.x, touch.clientY - hold.y) > HOLD_TOLERANCE)
            stopHolding();
    }, { passive: true });
    document.addEventListener('touchend', function (e) {
        stopHolding();
        if (heldLong)
            e.preventDefault(); // no click, which would follow the link
        heldLong = false;
    }, { passive: false });
    document.addEventListener('touchcancel', stopHolding);
    document.addEventListener('contextmenu', function (e) {
        if (hold !== null || heldLong)
            e.preventDefault();
    });

    // ---- The dialog

    /** Where a link led when it was clicked, and what it is called. */
    interface PeekTarget { href: string; pathname: string; search: string; name: string }

    function show(dialog: HTMLElement, link: HTMLAnchorElement, target: PeekTarget): void {
        const frame = dialog.querySelector<HTMLIFrameElement>('#peek-frame')!;
        const loading = dialog.querySelector<HTMLElement>('#peek-loading')!;
        const title = dialog.querySelector<HTMLElement>('.modal-title')!;
        const address = dialog.querySelector<HTMLElement>('#peek-address')!;
        const fullScreen = dialog.querySelector<HTMLAnchorElement>('#peek-full-screen')!;
        const closeButton = dialog.querySelector<HTMLButtonElement>('.btn-close')!;
        const close = () => bootstrap.Modal.getOrCreateInstance(dialog).hide();
        const focusedBefore = document.activeElement;
        let hasEditedSameFile = false; // whether the file of this page was opened in an editor there
        let hasChanged = false; // whether something was sent that may have changed what this page shows

        // The window of the page, while it is one of the app's: the raw bytes of a file have no scripts, and may not be looked into
        function page(): (Window & typeof globalThis) | null {
            try {
                const shown = frame.contentWindow as (Window & typeof globalThis) | null;
                return shown?.isInPeek ? shown : null;
            } catch {
                return null;
            }
        }

        // (Not decodeAddress: a "?" or "&" in a name stays escaped, as the parameters are shown as well)
        function readable(pathAndQuery: string): string {
            try {
                return decodeURI(pathAndQuery);
            } catch {
                return pathAndQuery;
            }
        }

        function showWhere(): void {
            const shown = page();
            if (!shown)
                return;
            const { pathname, search, hash } = shown.location;
            fullScreen.href = pathname + search + hash;
            address.textContent = readable(pathname + search);
            // (The site is the one around it)
            const site = ' • ' + dialog.dataset.siteTitle;
            title.textContent = shown.document.title.endsWith(site) ? shown.document.title.slice(0, -site.length) : shown.document.title;
        }

        title.textContent = target.name;
        address.textContent = readable(target.pathname + target.search);
        fullScreen.href = target.href;
        closeButton.setAttribute('key', 'Escape');
        frame.src = target.href;

        frame.addEventListener('load', function () {
            loading.hidden = true;
            const shown = page();
            if (!shown)
                return;
            showWhere();
            // Its script may change the address without loading a page
            (shown as unknown as { navigation?: EventTarget }).navigation?.addEventListener('currententrychange', () => showWhere());
            shown.addEventListener('pagehide', function () {
                loading.hidden = false;
                showKeyHints(false);
            });
            shown.closePeek = close;
            // (Not the file as Markdown for elsewhere, which is shown in the editor too)
            if (shown.location.pathname === window.location.pathname && shown.document.getElementById('file-editor-options')
                && !new URLSearchParams(shown.location.search).has('commonMark'))
                hasEditedSameFile = true;

            // The shortcuts of the dialog are shown with those of the page: that of the X only while Escape is left to it
            shown.document.addEventListener('notes:key-hints', function (e) {
                const areShown = (e as CustomEvent<boolean>).detail;
                if (areShown)
                    closeButton.toggleAttribute('key', false);
                if (!areShown || shown.wouldEscapeClosePeek?.())
                    closeButton.setAttribute('key', 'Escape');
                showKeyHints(areShown);
            });
            shown.addEventListener('keydown', function (e) {
                if (e.repeat || !matchesShortcutOf(fullScreen, e))
                    return;
                e.preventDefault();
                e.stopImmediatePropagation();
                fullScreen.click();
            }, true);

            const send = shown.fetch;
            shown.fetch = function (input, init) {
                // (Rendering or translating what isn't saved changes nothing)
                if ((init?.method ?? 'GET').toUpperCase() !== 'GET' && !/\?(render|commonMark)$/.test(String(input)))
                    hasChanged = true;
                return send.call(shown, input, init);
            };
            if (dialog.classList.contains('show'))
                shown.focus();
        });
        dialog.addEventListener('shown.bs.modal', () => frame.focus());
        // (As it is when it is used)
        fullScreen.addEventListener('pointerdown', showWhere);
        fullScreen.addEventListener('click', showWhere);

        // The keys are the peek's, also while the focus is on the frame of the dialog
        function handOn(e: KeyboardEvent): void {
            // (Another dialog over it: the password that something needs)
            if ([...document.querySelectorAll('.modal.show')].some(modal => modal !== dialog))
                return;
            const isOnButton = e.target instanceof Element && e.target.closest('#peek-modal button, #peek-modal a') !== null;
            if (e.key === 'Tab' || (isOnButton && (e.key === 'Enter' || e.key === ' ')))
                return;
            const shown = page();
            if (!shown)
                return; // (none yet, or the bytes of a file: the dialog has its own keys then, shortcuts.ts)
            e.stopImmediatePropagation();
            const { key, code, location, repeat, isComposing, ctrlKey, altKey, shiftKey, metaKey } = e;
            const copy = new shown.KeyboardEvent(e.type, {
                key, code, location, repeat, isComposing, ctrlKey, altKey, shiftKey, metaKey, bubbles: true, cancelable: true
            });
            if (!(shown.document.activeElement ?? shown.document.body).dispatchEvent(copy))
                e.preventDefault();
        }
        window.addEventListener('keydown', handOn, true);
        window.addEventListener('keyup', handOn, true);

        dialog.addEventListener('hide.bs.modal', function (e) {
            // Closing it leaves its page, which the browser asks nothing for: the page is asked here as the browser would (beforeunload)
            const shown = page();
            if (shown && !shown.dispatchEvent(new shown.Event('beforeunload', { cancelable: true })) && !confirm(dialog.dataset.leaveText))
                e.preventDefault();
        });
        dialog.addEventListener('hidden.bs.modal', function () {
            window.removeEventListener('keydown', handOn, true);
            window.removeEventListener('keyup', handOn, true);
            if (hasEditedSameFile && window.continueFromPeek?.())
                return;
            // This page is shown as it is now, unless something in it would be lost
            if (hasChanged && window.dispatchEvent(new Event('beforeunload', { cancelable: true }))) {
                try {
                    if (document.querySelector('.entry-row'))
                        sessionStorage.setItem(KEEP_SELECTION_KEY, '1');
                } catch { }
                window.location.reload();
                return;
            }
            (focusedBefore instanceof HTMLElement && focusedBefore !== document.body && focusedBefore.isConnected ? focusedBefore : link).focus();
        });
    }

    // ---- The page in it

    if (!window.isInPeek)
        return;
    document.documentElement.classList.add('in-peek');

    // What is no page of an entry leaves the peek: other sites and the bytes of a file open in a new tab, the app's own pages (the login) in
    // place of everything
    document.addEventListener('click', function (e) {
        const link = linkOf(e.target, 'a[href]');
        if (!link || link.target || link.hasAttribute('download'))
            return;
        if (link.origin !== window.location.origin || new URLSearchParams(link.search).has('raw'))
            link.target = '_blank';
        else if (isAppAddress(link.pathname))
            link.target = '_top';
    }, true);

    // Escape closes the peek where it does nothing else. What it does is looked at before anything handles it (a dialog is closed by it, a
    // field is left), and whether something did once everything had the chance to.
    const MEANS_SOMETHING = '.modal.show, .dropdown-menu.show';
    const FIELDS = 'input, textarea, select, .cm-content';
    window.wouldEscapeClosePeek = () => document.fullscreenElement === null && document.querySelector(MEANS_SOMETHING) === null
        && !isEscapeTaken();
    let didSomething = false;
    window.addEventListener('keydown', function (e) {
        const target = e.target instanceof Element ? e.target : null;
        didSomething = e.isComposing || document.fullscreenElement !== null || document.querySelector(MEANS_SOMETHING) !== null
            || (target !== null && target.matches(FIELDS) && !target.closest('.monaco-editor'));
    }, true);
    window.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && !e.repeat && !didSomething && !e.defaultPrevented)
            window.closePeek?.();
    });
})();
