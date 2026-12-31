// The card of an entry (docs/usage/references.md, The card): pointing at a reference to it, or at its name in a listing, shows what is in it
// (GET ?card), next to the mouse. It is only to look at: nothing in it can be clicked or focused, and it goes away with the mouse. Links outside
// of a rendered file have it with data-card="true", also those that come into the page later.
//
//   entryCards.showBeside(link, box)   shows the card of the link's entry at the right of the box, as high as the link (the runner)
//   entryCards.close()                 closes the card
(function () {
    const KEPT_MS = 30_000; // how long what was loaded is shown again without asking
    const PATIENCE_MS = 250; // how long a card that isn't wanted any more may keep the next one waiting
    const MARGIN_PX = 8; // to the edges of the window
    const MOUSE_GAP_PX = 16;
    const FINGER_GAP_PX = 28; // (a finger covers more than the tip of the mouse)
    const FOCUS_GAP_PX = 6;
    const BESIDE_GAP_PX = 8;
    const LEAST_WIDTH_BESIDE_PX = 240; // with less room than that beside the box, there is no card

    const REFERENCES = '[data-rendered-markdown] a.reference'; // (in the file, or the table of a list)
    const LINKS = REFERENCES + ', a[data-card="true"]';
    const texts = textsOf('markdown-texts');

    /** What the card stands next to: a point (the mouse, a finger), or the reference itself. */
    interface Anchor { left: number; right: number; top: number; bottom: number; gap: number }
    type OpenedBy = 'mouse' | 'touch' | 'focus' | 'beside';

    interface Opened {
        link: HTMLAnchorElement;
        by: OpenedBy;
        anchor: Anchor;
        card: HTMLElement | null;
        /** What it stands at the right of (for 'beside'). */
        box: HTMLElement | null;
        /** The link, or what is pointed at in it (a dot of the breadcrumb), whose tooltip the card shows instead. */
        titled: HTMLElement;
        title: string;
    }
    let opened: Opened | null = null;

    const referenceOf = (target: EventTarget | null) => target instanceof Element ? target.closest<HTMLAnchorElement>(LINKS) : null;
    function titledIn(link: HTMLAnchorElement, target: Element): HTMLElement {
        const titled = target.closest<HTMLElement>('[title]');
        return titled && link.contains(titled) ? titled : link;
    }
    const pointAt = (e: MouseEvent, gap: number): Anchor => ({ left: e.clientX, right: e.clientX, top: e.clientY, bottom: e.clientY, gap });

    function aroundLink(link: HTMLElement): Anchor {
        const { left, top, bottom } = link.getClientRects()[0] ?? link.getBoundingClientRect(); // (its first line)
        return { left, right: left, top, bottom, gap: FOCUS_GAP_PX };
    }

    /** As high as the link, or as the end of the box where the link is scrolled out of it. */
    function besideBox(link: HTMLElement, box: HTMLElement): Anchor {
        const { left, right, top, bottom } = box.getBoundingClientRect();
        const linkTop = Math.max(top, Math.min(link.getBoundingClientRect().top, bottom));
        return { left, right, top: linkTop, bottom: linkTop, gap: BESIDE_GAP_PX };
    }

    // ---- What is in it

    interface LoadedCard { at: number; html: Promise<string | null>; request: AbortController }
    const loaded = new Map<string, LoadedCard>();
    let loading: LoadedCard | null = null;

    const knownOf = (address: URL) => {
        const known = loaded.get(address.href);
        // (What this page is of may have been saved since)
        if (address.pathname === location.pathname && known !== loading)
            return null;
        return known && performance.now() - known.at < KEPT_MS ? known.html : null;
    };

    // Asked for at once, but one at a time: what is pointed at while another card is on its way waits for that, and only the last of them is still
    // wanted then. So moving over many names asks the server for no more than it answers meanwhile. Undefined if it isn't wanted any more.
    async function load(address: URL, isWanted: () => boolean): Promise<string | null | undefined> {
        while (knownOf(address) === null && loading) {
            const before = loading;
            const patience = Math.max(0, before.at + PATIENCE_MS - performance.now());
            await Promise.race([before.html, new Promise(resolve => setTimeout(resolve, patience))]);
            if (!isWanted())
                return undefined;
            if (loading === before) {
                before.request.abort();
                loading = null;
            }
        }
        return knownOf(address) ?? ask(address).html;
    }

    function ask(address: URL): LoadedCard {
        const request = new AbortController();
        // (Pointing at something doesn't ask for a password)
        const html = window.fetchWithoutAsking(address, { signal: request.signal })
            .then(response => response.ok ? response.text() : null).catch(() => null);
        const card = loading = { at: performance.now(), html, request };
        loaded.set(address.href, card);
        void html.then(function (text) {
            if (loading === card)
                loading = null;
            // (What failed is tried again the next time)
            if (text === null && loaded.get(address.href) === card)
                loaded.delete(address.href);
        });
        return card;
    }

    function cardAddressOf(link: HTMLAnchorElement): URL {
        const address = new URL(link.href);
        let section = address.hash.slice(1);
        try {
            section = decodeURIComponent(section);
        } catch { } // (a "%" that is just one)
        address.hash = '';
        // (A listing may lead to the editor, which has the same card)
        if (!link.matches(REFERENCES))
            address.search = '';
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

    function makeCard(html: string | null, link: HTMLAnchorElement, title: string): HTMLElement {
        const card = document.createElement('div');
        card.id = 'reference-card';
        card.className = 'markdown-body';
        card.classList.toggle('is-over-dialog', link.closest('.modal') !== null);
        card.inert = true;
        if (title !== '') {
            const line = document.createElement('div');
            line.className = 'reference-card-title';
            line.textContent = title;
            card.append(line);
        }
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
        const { card, anchor, by } = opened;
        card.style.maxHeight = '';
        if (by === 'beside') {
            placeBeside(card, anchor);
            return;
        }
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
        showWhetherCutOff(card);
    }

    const roomBeside = (anchor: Anchor) => document.documentElement.clientWidth - MARGIN_PX - anchor.right - anchor.gap;

    function placeBeside(card: HTMLElement, anchor: Anchor): void {
        card.style.maxWidth = `min(28rem, ${roomBeside(anchor)}px)`;
        card.style.left = anchor.right + anchor.gap + 'px';
        // As high as the link, or higher up where it would reach out of the window
        const lowest = document.documentElement.clientHeight - MARGIN_PX - card.getBoundingClientRect().height;
        card.style.top = Math.max(MARGIN_PX, Math.min(anchor.top, lowest)) + 'px';
        showWhetherCutOff(card);
    }

    function showWhetherCutOff(card: HTMLElement): void {
        card.classList.toggle('is-cut-off', card.scrollHeight > card.clientHeight + 1);
    }

    // Pictures, math and diagrams make it larger once they are there. (Only its contents tell: the card itself is sized by placing it)
    const resized = new ResizeObserver(place);
    // The live preview may take the reference out of the page, which no event of the mouse tells
    const removed = new MutationObserver(() => opened && !opened.link.isConnected && close());

    // ---- Opening and closing it

    async function open(link: HTMLAnchorElement, by: OpenedBy, anchor: Anchor, box: HTMLElement | null = null,
        titled: HTMLElement = link): Promise<void> {
        // Going through the results of the runner, the card of the one before stays until the next is there, so that it doesn't flicker
        const before = by === 'beside' && opened?.by === 'beside' ? opened.card : null;
        close(before);
        before?.classList.add('is-outdated');
        const opening: Opened = opened = { link, by, anchor, card: before, box, titled, title: titled.title };
        if (by === 'mouse')
            titled.removeAttribute('title'); // (the browser would show it over the card)
        removed.observe(link.closest('[data-rendered-markdown], .modal') ?? document.body, { childList: true, subtree: true });

        const html = await load(cardAddressOf(link), () => opened === opening);
        if (opened !== opening || html === undefined)
            return;
        before?.remove();
        const card = opening.card = makeCard(html, link, opening.title);
        document.body.append(card);
        const contents = [...card.children];
        place();
        for (const element of contents)
            resized.observe(element);
        await markdownRendering.render(contents);
        if (opened === opening)
            place();
    }

    function close(keptCard: HTMLElement | null = null): void {
        if (!opened)
            return;
        if (opened.by === 'mouse' && opened.title !== '')
            opened.titled.title = opened.title;
        if (opened.card !== keptCard)
            opened.card?.remove();
        opened = null;
        resized.disconnect();
        removed.disconnect();
    }

    function showBeside(link: HTMLAnchorElement, box: HTMLElement): void {
        if (opened?.by === 'beside' && opened.link === link)
            return;
        const anchor = besideBox(link, box);
        if (roomBeside(anchor) < LEAST_WIDTH_BESIDE_PX)
            close();
        else
            void open(link, 'beside', anchor, box);
    }

    window.entryCards = { showBeside, close: () => close() };

    // ---- The mouse (or a pen that hovers)

    document.addEventListener('pointerover', function (e) {
        const link = referenceOf(e.target);
        // (While the runner shows one, what happens to be under the mouse doesn't take its place)
        if (link && e.pointerType !== 'touch' && e.buttons === 0 && opened?.by !== 'beside' && !(opened?.link === link && opened.by === 'mouse'))
            void open(link, 'mouse', pointAt(e, MOUSE_GAP_PX), null, titledIn(link, e.target as Element));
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
            void open(link, 'focus', aroundLink(link));
    });
    document.addEventListener('focusout', () => opened?.by === 'focus' && close());
    window.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape' || !opened?.card || opened.by === 'beside') // (the runner closes with its card)
            return;
        // (It only closes the card, not also the peek that this page is in, say)
        e.preventDefault();
        e.stopImmediatePropagation();
        close();
    }, true);

    // ---- A finger: the first tap on a reference in a text shows the card, one more while it is there opens the entry. In a listing a tap opens it

    let isTouch = false;
    document.addEventListener('pointerdown', e => isTouch = e.pointerType === 'touch', true);
    document.addEventListener('click', function (e) {
        const link = referenceOf(e.target);
        if (link?.matches(REFERENCES) && isTouch && e.detail > 0 && !(opened?.link === link && opened.by === 'touch')) {
            e.preventDefault();
            void open(link, 'touch', pointAt(e, FINGER_GAP_PX));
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
        } else if (opened?.by === 'beside') {
            opened.anchor = besideBox(opened.link, opened.box!);
            place();
        } else if (opened?.by === 'touch')
            close();
    }, { passive: true, capture: true }); // (also of a dialog, whose scrolling only it is told of)
    for (const event of ['resize', 'blur', 'pagehide'])
        window.addEventListener(event, () => close());
    document.addEventListener('show.bs.modal', () => close()); // (the peek, by Shift and a click or by holding a finger)
    document.addEventListener('hide.bs.modal', () => close()); // (the dialog that the link is in)
})();
