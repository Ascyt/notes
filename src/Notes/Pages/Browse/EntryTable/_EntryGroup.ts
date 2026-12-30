// The tables of a listing (_EntryGroup.cshtml): Alt and a click (or Alt+Enter) on a markdown file (data-has-editor="true") opens it in the other
// of its views: in its editor (?edit) where its link leads to its rendered view, and the other way round where openMarkdownIn has the link lead to
// the editor (data-opens-in-editor="true"); with Ctrl or the middle button in a new tab. Without this, the browser would download the file on Alt
// and a click. On a value of an item (_ItemCells.cshtml) they open its editor at the character that was clicked.
(function () {
    // The address of the other view: the link with ?edit added to what it already asks for (an earlier state: ?before=…), or taken out of it
    function otherViewOf(link: HTMLAnchorElement): string {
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

    // The editor of the item at the value that is clicked. Beside its text it is the start of the value, and nothing more is said if the item
    // doesn't have the field: the editor starts where it usually does.
    function editorAtValue(e: MouseEvent): string | null {
        const cell = e.altKey && e.target instanceof Element ? e.target.closest<HTMLElement>('.item-value') : null;
        const link = cell?.closest('tr')!.querySelector<HTMLAnchorElement>('a[data-has-editor="true"][href]');
        if (!cell || !link)
            return null;
        const editor = link.dataset.opensInEditor === 'true' ? link.getAttribute('href')! : otherViewOf(link);
        const character = editorPlace.characterAt(e.clientX, e.clientY);
        const value = character?.node.parentElement!.closest<HTMLElement>('.item-value > [data-edit-line]') ?? null;
        if (character && value && cell.contains(value)) {
            const { editLine, editColumn, editLastLine } = value.dataset;
            return editor + editorPlace.fragmentOf({ line: editLine!, column: editColumn!, lastLine: editLastLine! }, editorPlace.textBefore(value, character));
        }
        const { editLine, editColumn } = cell.dataset;
        return editLine ? editor + editorPlace.fragmentOf({ line: editLine, column: editColumn! }, '') : editor;
    }

    // (Before anything else has the click: the links and cards in a value don't open then)
    function openOther(e: MouseEvent, inNewTab: boolean): void {
        const link = linkOf(e);
        const address = link ? otherViewOf(link) : editorAtValue(e);
        if (address === null)
            return;
        e.preventDefault();
        e.stopPropagation();
        if (inNewTab)
            window.open(address, '_blank');
        else
            window.location.href = address;
    }

    document.addEventListener('click', function (e) {
        if (e.button === 0)
            openOther(e, e.ctrlKey || e.metaKey);
    }, true);

    document.addEventListener('auxclick', function (e) {
        if (e.button === 1)
            openOther(e, true);
    }, true);
})();
