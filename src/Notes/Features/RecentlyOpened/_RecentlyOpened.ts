// What the user recently opened further down in the directory (_RecentlyOpened.cshtml): HTMX fetches it once the page is there. The server tells the
// paths that belong in it whenever they change (the message 'recentlyOpened', see RecentlyOpenedLiveUpdates): where others are shown, it is
// fetched again.
(function () {
    const section = () => document.getElementById('recently-opened')!;
    let told: string | null = null; // the paths the server told last, as one text
    let isFetching = section().querySelector('.loading-extra') !== null;
    let toldMeanwhile = false; // while it was being fetched

    const shown = () => [...section().querySelectorAll<HTMLElement>('.recent-entry')].map(row => row.dataset.path).join('\n');

    function fetchIfChanged(): void {
        if (isFetching || told === null || told === shown())
            return;
        isFetching = true;
        htmx.trigger(section(), 'notes:refresh');
    }

    live.on('recentlyOpened', function (data) {
        told = (data as string[]).slice(0, Number(section().dataset.maxEntries)).join('\n');
        toldMeanwhile = isFetching;
        fetchIfChanged();
    });

    // The server leaves out what this tab showed before, also while it doesn't know yet that the tab went on to this page
    document.addEventListener('htmx:configRequest', function (e) {
        if (e.target === section())
            (e as CustomEvent<{ parameters: Record<string, string> }>).detail.parameters.tab = live.tabId;
    });
    document.addEventListener('htmx:afterRequest', function (e) {
        // (Not the detail's own elt: that is the parent, once the section was put in place of itself)
        const { requestConfig, successful } = (e as CustomEvent<{ requestConfig: { elt: Element }; successful: boolean }>).detail;
        if (requestConfig.elt.id !== 'recently-opened')
            return;
        isFetching = false;
        // It is only an extra: where it can't be fetched, it isn't there
        if (!successful)
            section().replaceChildren();
        else if (toldMeanwhile) {
            toldMeanwhile = false;
            fetchIfChanged();
        }
    });
})();
