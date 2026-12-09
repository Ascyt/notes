// The tables of the directories and files of a listing (_EntryGroup.cshtml): Alt and a click (or Alt+Enter) on a file that opens rendered
// (data-has-editor="true", a markdown file) opens it in its editor instead (?edit), with Ctrl or the middle button in a new tab. Without this, the
// browser would download the file on Alt and a click.
(function () {
    // The address of the link with ?edit added to what it already asks for (an earlier state: ?before=…)
    function editAddressOf(link: HTMLAnchorElement): string {
        const href = link.getAttribute('href')!;
        return href + (href.includes('?') ? '&' : '?') + 'edit';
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
