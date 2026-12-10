// The tables of a listing (_EntryGroup.cshtml): Alt and a click (or Alt+Enter) on a markdown file (data-has-editor="true") opens it in the other
// of its views: in its editor (?edit) where its link leads to its rendered view, and the other way round where openMarkdownIn has the link lead to
// the editor (data-opens-in-editor="true"); with Ctrl or the middle button in a new tab. Without this, the browser would download the file on Alt
// and a click.
(function () {
    // The address of the link with ?edit added to what it already asks for (an earlier state: ?before=…), or taken out of it
    function editAddressOf(link: HTMLAnchorElement): string {
        const href = link.getAttribute('href')!;
        if (link.dataset.opensInEditor !== 'true')
            return href + (href.includes('?') ? '&' : '?') + 'edit';
        const url = new URL(href, window.location.href);
        url.searchParams.delete('edit');
        return url.pathname + url.search + url.hash;
    }

    function linkOf(e: MouseEvent): HTMLAnchorElement | null {
        if (!e.altKey || !(e.target instanceof Element))
            return null;
        return e.target.closest<HTMLAnchorElement>('a[data-has-editor="true"][href]');
    }

    document.addEventListener('click', function (e) {
        const link = linkOf(e);
        if (!link || e.button !== 0)
            return;
        e.preventDefault();
        if (e.ctrlKey || e.metaKey)
            window.open(editAddressOf(link), '_blank');
        else
            window.location.href = editAddressOf(link);
    });

    document.addEventListener('auxclick', function (e) {
        const link = linkOf(e);
        if (!link || e.button !== 1)
            return;
        e.preventDefault();
        window.open(editAddressOf(link), '_blank');
    });
})();
