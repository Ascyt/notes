// The card of a reference to another entry (docs/usage/references.md, The card): pointing at it shows what is in the entry (GET ?card), next to
// the mouse. It is only to look at: nothing in it can be clicked or focused, and it goes away with the mouse. Links outside of a rendered file
// have it with data-card, also those that come into the page later (the list of usable keywords, _UsableKeywordDirectory.cshtml).
(function () {
    const DELAY_MS = 150; // resting on the reference, so that moving over a text doesn't make cards flash up
    const KEPT_MS = 30_000; // how long what was loaded is shown again without asking
    const MARGIN_PX = 8; // to the edges of the window
    const MOUSE_GAP_PX = 16;
    const FINGER_GAP_PX = 28; // (a finger covers more than the tip of the mouse)
    const FOCUS_GAP_PX = 6;

    const LINKS = '[data-rendered-markdown] a.reference, a[data-card]'; // (in the file, or the table of a list)
    const texts = textsOf('markdown-texts');

    /** What the card stands next to: a point (the mouse, a finger), or the reference itself. */
    interface Anchor { left: number; right: number; top: number; bottom: number; gap: number }
    type OpenedBy = 'mouse' | 'touch' | 'focus';

    let opened: { link: HTMLAnchorElement; by: OpenedBy; anchor: Anchor; card: HTMLElement | null; timer: number } | null = null;

    const referenceOf = (target: EventTarget | null) => target instanceof Element ? target.closest<HTMLAnchorElement>(LINKS) : null;
    const pointAt = (e: MouseEvent, gap: number): Anchor => ({ left: e.clientX, right: e.clientX, top: e.clientY, bottom: e.clientY, gap });

    function aroundLink(link: HTMLElement): Anchor {
        const { left, top, bottom } = link.getClientRects()[0] ?? link.getBoundingClientRect(); // (its first line)
        return { left, right: left, top, bottom, gap: FOCUS_GAP_PX };
    }

    // ---- What is in it

    const loaded = new Map<string, { at: number; html: Promise<string | null> }>();

    function load(address: URL): Promise<string | null> {
        const known = loaded.get(address.href);
        if (known && performance.now() - known.at < KEPT_MS)
            return known.html;
        // (Pointing at something doesn't ask for a password)
        const html = window.fetchWithoutAsking(address).then(response => response.ok ? response.text() : null, () => null);
        loaded.set(address.href, { at: performance.now(), html });
        // (What failed is tried again the next time)
        void html.then(text => text === null && loaded.delete(address.href));
        return html;
    }

    function cardAddressOf(link: HTMLAnchorElement): URL {
        const address = new URL(link.href);
        let section = address.hash.slice(1);
        try {
            section = decodeURIComponent(section);
        } catch { } // (a "%" that is just one)
        address.hash = '';
        address.searchParams.set('card', section.replace(/^user-content-/, ''));
        return address;
    }

    function contentsOf(html: string, link: HTMLAnchorElement): Element[] {
        // Nothing is loaded in a document of its own, until the addresses lead from the entry instead of from this page
        const contents = new DOMParser().parseFromString(html, 'text/html').body;
        const base = link.origin + link.pathname;
        for (const element of contents.querySelectorAll('[src]'))
            element.setAttribute('src', new URL(element.getAttribute('src')!, base).href);
        // What only the page's own text may have, or only does something where it can be pointed at
        for (const element of contents.querySelectorAll('[id]'))
            element.removeAttribute('id');
        for (const element of contents.querySelectorAll('abbr[title]'))
            element.removeAttribute('title');
        return [...contents.children];
    }

    function makeCard(html: string | null, link: HTMLAnchorElement): HTMLElement {
        const card = document.createElement('div');
        card.id = 'reference-card';
        card.className = 'markdown-body';
        card.classList.toggle('is-over-dialog', link.closest('.modal') !== null);
        card.inert = true;
        if (html === null) {
            const message = document.createElement('p');
            message.className = 'text-secondary';
            message.textContent = texts.cardNotShown;
            card.append(message);
            return card;
        }
        card.append(...contentsOf(html, link));
        for (const video of card.querySelectorAll<HTMLVideoElement>(':scope > video')) {
            video.muted = true; // (the attribute only counts for a video of the page as it was loaded)
            if (!window.matchMedia('(prefers-reduced-motion: reduce)').matches)
                void video.play().catch(() => undefined);
        }
        return card;
    }

    // ---- Where it is: at the bottom right of what it stands next to, or at the left and above where there isn't enough room

    function place(): void {
        if (!opened?.card)
            return;
        const { card, anchor } = opened;
        card.style.maxHeight = '';
        const { width, height } = card.getBoundingClientRect(); // (at most as large as is comfortable, _ReferenceCard.scss)
        const { clientWidth, clientHeight } = document.documentElement;

        const isRoomRight = anchor.right + anchor.gap + width <= clientWidth - MARGIN_PX;
        const left = isRoomRight ? anchor.right + anchor.gap : anchor.left - anchor.gap - width;
        // (On a phone there is room at neither side: it is above or below in any case)
        card.style.left = Math.max(MARGIN_PX, Math.min(left, clientWidth - MARGIN_PX - width)) + 'px';

        const roomBelow = clientHeight - MARGIN_PX - anchor.bottom - anchor.gap;
        const roomAbove = anchor.top - anchor.gap - MARGIN_PX;
        const isBelow = height <= roomBelow || roomBelow >= roomAbove;
        const shownHeight = Math.min(height, Math.max(0, isBelow ? roomBelow : roomAbove));
        card.style.maxHeight = shownHeight + 'px';
        card.style.top = (isBelow ? anchor.bottom + anchor.gap : anchor.top - anchor.gap - shownHeight) + 'px';
        card.classList.toggle('is-cut-off', card.scrollHeight > card.clientHeight + 1);
    }

    // Pictures, math and diagrams make it larger once they are there. (Only its contents tell: the card itself is sized by placing it)
    const resized = new ResizeObserver(place);
    // The live preview may take the reference out of the page, which no event of the mouse tells
    const removed = new MutationObserver(() => opened && !opened.link.isConnected && close());

    // ---- Opening and closing it

    function open(link: HTMLAnchorElement, by: OpenedBy, anchor: Anchor): void {
        close();
        const opening = opened = { link, by, anchor, card: null as HTMLElement | null, timer: 0 };
        opening.timer = window.setTimeout(async function () {
            const html = await load(cardAddressOf(link));
            if (opened !== opening)
                return;
            const card = opening.card = makeCard(html, link);
            document.body.append(card);
            const contents = [...card.children];
            place();
            for (const element of contents)
                resized.observe(element);
            await markdownRendering.render(contents);
            if (opened === opening)
                place();
        }, by === 'touch' ? 0 : DELAY_MS);
        removed.observe(link.closest('[data-rendered-markdown], .modal') ?? document.body, { childList: true, subtree: true });
    }

    function close(): void {
        if (!opened)
            return;
        clearTimeout(opened.timer);
        opened.card?.remove();
        opened = null;
        resized.disconnect();
        removed.disconnect();
    }

    // ---- The mouse (or a pen that hovers)

    document.addEventListener('pointerover', function (e) {
        const link = referenceOf(e.target);
        if (link && e.pointerType !== 'touch' && e.buttons === 0 && !(opened?.link === link && opened.by === 'mouse'))
            open(link, 'mouse', pointAt(e, MOUSE_GAP_PX));
    });
    document.addEventListener('pointerout', function (e) {
        const link = referenceOf(e.target);
        if (link && opened?.link === link && opened.by === 'mouse' && !link.contains(e.relatedTarget as Node | null))
            close();
    });
    document.addEventListener('pointermove', function (e) {
        if (opened?.by !== 'mouse')
            return;
        opened.anchor = pointAt(e, MOUSE_GAP_PX);
        place();
    });

    // ---- The keyboard

    document.addEventListener('focusin', function (e) {
        const link = referenceOf(e.target);
        if (link?.matches(':focus-visible'))
            open(link, 'focus', aroundLink(link));
    });
    document.addEventListener('focusout', () => opened?.by === 'focus' && close());
    window.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape' || !opened?.card)
            return;
        // (It only closes the card, not also the peek that this page is in, say)
        e.preventDefault();
        e.stopImmediatePropagation();
        close();
    }, true);

    // ---- A finger: the first tap shows the card, one more while it is there opens the entry

    let isTouch = false;
    document.addEventListener('pointerdown', e => isTouch = e.pointerType === 'touch', true);
    document.addEventListener('click', function (e) {
        const link = referenceOf(e.target);
        if (link && isTouch && e.detail > 0 && !(opened?.link === link && opened.by === 'touch')) {
            e.preventDefault();
            open(link, 'touch', pointAt(e, FINGER_GAP_PX));
            return;
        }
        // Somewhere else, or on the way to the entry
        close();
    });

    // ---- Everything around it

    window.addEventListener('scroll', function () {
        if (opened?.by === 'focus') {
            // (Moving the focus onto it may have scrolled to it)
            opened.anchor = aroundLink(opened.link);
            place();
        } else if (opened?.by === 'touch')
            close();
    }, { passive: true, capture: true }); // (also of a dialog, whose scrolling only it is told of)
    window.addEventListener('resize', close);
    window.addEventListener('blur', close);
    window.addEventListener('pagehide', close);
    document.addEventListener('show.bs.modal', close); // (the peek, by Shift and a click or by holding a finger)
    document.addEventListener('hide.bs.modal', close); // (the dialog that the link is in)
})();
