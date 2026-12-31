// The sections of a rendered markdown file: a link after each heading (and the name of each field) that puts its section into the address bar,
// and going to the section that the address names (#prices).
//
//   markdownSections.addLinks(headings)   puts the link after each of the headings and names
//   markdownSections.ofAddress()          what the address names, or null
//   markdownSections.goTo(section)        scrolls to it
//
// The ids in the text have a prefix (MarkdownAttributes.IdPrefix), so that none can be that of something of the page itself. Addresses are
// written without it, which the browser doesn't find by itself; one with it is shortened.
(function () {
    const ID_PREFIX = 'user-content-';
    const GAP_PX = 8; // above the section

    // The file, or the table of a list, which has no sections. (None on a page that only has cards, reference-cards.ts)
    const preview = document.querySelector<HTMLElement>('[data-rendered-markdown]');
    const texts = textsOf('markdown-texts');

    function nameIn(hash: string): string {
        let name = hash.slice(1);
        try {
            name = decodeURIComponent(name);
        } catch { } // (a "%" that is just one)
        return name.startsWith(ID_PREFIX) ? name.slice(ID_PREFIX.length) : name;
    }

    function ofAddress(): HTMLElement | null {
        const name = nameIn(window.location.hash);
        const section = name ? document.getElementById(ID_PREFIX + name) : null;
        return section && preview?.contains(section) ? section : null;
    }

    function putIntoAddress(name: string): void {
        history.replaceState(history.state, '', window.location.pathname + window.location.search + '#' + encodeURIComponent(name));
    }

    function goTo(section: HTMLElement): void {
        // (Not scrollIntoView: until the page has loaded, it would put the section under the navbar and the toolbar)
        const top = section.getBoundingClientRect().top + window.scrollY - sourceScrollers.coveredHeight() - GAP_PX;
        window.scrollTo({ top, behavior: 'instant' });
        putIntoAddress(section.id.slice(ID_PREFIX.length));
    }

    function goToAddress(): void {
        const section = ofAddress();
        if (section)
            goTo(section);
    }

    function addLinks(headings: HTMLElement[]): void {
        for (const heading of headings) {
            if (!heading.id.startsWith(ID_PREFIX))
                continue;
            const link = document.createElement('a');
            link.className = 'markdown-section-link';
            link.href = '#' + encodeURIComponent(heading.id.slice(ID_PREFIX.length));
            link.title = texts.linkToSection;
            link.ariaLabel = texts.linkToSection;
            const icon = document.createElement('i');
            icon.className = 'fa-solid fa-link';
            link.append(icon);
            heading.append(link);
        }
    }

    // The link only changes the address: the heading is on the screen already, and stays where it is
    preview?.addEventListener('click', function (e) {
        if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey || !(e.target instanceof Element))
            return;
        const sectionLink = e.target.closest<HTMLAnchorElement>('.markdown-section-link');
        if (sectionLink) {
            e.preventDefault();
            putIntoAddress(nameIn(sectionLink.hash));
            return;
        }
        // A link to the section that the address names already changes nothing in the browser's eyes, so it wouldn't go there again
        const link = e.target.closest<HTMLAnchorElement>('a[href*="#"]');
        if (link && link.pathname === window.location.pathname && link.search === window.location.search && link.target !== '_blank'
            && link.host === window.location.host && nameIn(link.hash) === nameIn(window.location.hash) && ofAddress()) {
            e.preventDefault();
            goToAddress();
        }
    });

    // A tapped heading shows its link, until something else is tapped (there is no pointing at it on a touch screen)
    document.addEventListener('click', function (e) {
        const tapped = e.target instanceof Element ? e.target.closest('[data-rendered-markdown] :is(h1, h2, h3, h4, h5, h6, .markdown-fields > dt)') : null;
        for (const heading of preview?.querySelectorAll('.is-tapped') ?? [])
            heading.classList.toggle('is-tapped', heading === tapped);
        tapped?.classList.add('is-tapped');
    });

    // A link within the page, an address typed over this one, or going back
    window.addEventListener('hashchange', goToAddress);

    window.markdownSections = { addLinks, ofAddress, goTo };
})();
