// What the user recently opened further down in the directory (_RecentlyOpened.cshtml): the last part of the listing, which the server keeps up to
// date over the live connection (the message 'recentlyOpened', see RecentlyOpenedLiveUpdates). It is there only while it has something in it.
(function () {
    interface RecentEntry {
        address: string;
        path: string;
        folder: string;
        name: string;
        shownName: string;
        icon: string;
        hasEditor: boolean;
        opensInEditor: boolean;
    }

    const group = document.getElementById('recently-opened-group') as HTMLTableElement;
    const template = document.getElementById('recently-opened-row') as HTMLTemplateElement;
    const rows = group.tBodies[0];
    const maxEntries = Number(group.dataset.maxEntries);

    function rowOf(entry: RecentEntry): HTMLElement {
        const row = template.content.firstElementChild!.cloneNode(true) as HTMLElement;
        row.dataset.path = entry.path;
        row.querySelector('i')!.className = entry.icon;
        // (The data- attributes are those of the listing's links: Alt and a click opens the other view of a Markdown file, _EntryGroup.ts)
        const link = row.querySelector('a')!;
        link.href = entry.address;
        link.textContent = entry.shownName;
        link.title = entry.path;
        link.dataset.hasEditor = String(entry.hasEditor);
        link.dataset.opensInEditor = String(entry.opensInEditor);
        if (entry.shownName !== entry.name)
            link.setAttribute('key-held-text', entry.name);
        row.querySelector('.recent-entry-folder')!.textContent = entry.folder;
        return row;
    }

    live.on('recentlyOpened', function (data) {
        const entries = (data as RecentEntry[]).slice(0, maxEntries);
        // (The rows are made anew: the focus stays on the entry it was on)
        const focused = document.activeElement?.closest<HTMLElement>('.recent-entry')?.dataset.path;
        rows.replaceChildren(...entries.map(rowOf));
        group.hidden = entries.length === 0;
        if (focused !== undefined)
            [...rows.rows].find(row => row.dataset.path === focused)?.querySelector('a')?.focus();
    });
})();
