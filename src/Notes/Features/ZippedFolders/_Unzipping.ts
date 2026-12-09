// Waiting for an archived folder to be unzipped (ArchiveGate on the server), on every page:
//
// - The page of an entry in a folder that is still being unzipped (#unzipping) shows how far it got, and is loaded again once it is done.
// - A request of the page's scripts that the server answers with 503 and X-Notes-Unzipping (the folder was zipped again meanwhile, say,
//   while a file in it was edited) covers the page with how far it got, and is sent again once it is done: nothing that was being done
//   (an edit that wasn't saved yet) is lost.
//
// The folder is asked to be unzipped (GET <folder>?unzip, which starts it if it isn't yet, waits a moment, and answers { done, progress }, or
// why it failed). How far it got the server tells (the live message 'archivedFolders': the folders being unzipped or zipped now); once it
// is no longer in it, the folder is asked again, which says how it ended.
//
// The archive button of the navbar (#zip-button) zips every archived folder that is unzipped now (POST ?zip).
//
// An archived folder of the listing that is being zipped has a bar after its name, kept up to date by the same message; once it is no longer
// in it, the folder is asked once how it is kept now (GET <folder>?zipping).
(function () {
    const HEADER = 'X-Notes-Unzipping';
    const texts = textsOf('unzip-texts');
    const fetchBefore = window.fetch; // (that of the password dialog, which asks for a password first where one is needed)

    // An archived folder being unzipped or zipped, as the server tells it
    interface FolderWork {
        address: string;
        state: 'unzipping' | 'zipping';
        progress: number;
        status?: WorkStatus;
    }

    // What the server told last (and how many times it told, to know whether it told anything since), and who waits for it to change
    let working: FolderWork[] = [];
    let told = 0;
    const waiting = new Set<() => void>();
    live.on('archivedFolders', function (data) {
        working = data as FolderWork[];
        told++;
        waiting.forEach(check => check());
    });

    const workOn = (address: string) => working.find(work => work.address.toLowerCase() === address.toLowerCase());

    // Until the server tells something since `since` (a count of `told`) without the folder being unzipped; telling how far it got meanwhile
    function untilNotUnzipping(address: string, since: number, setProgress: (fraction: number, status?: WorkStatus | null) => void): Promise<void> {
        return new Promise(function (resolve) {
            const check = function (): void {
                if (told === since)
                    return;
                const work = workOn(address);
                if (work?.state === 'unzipping') {
                    setProgress(work.progress, work.status);
                    return;
                }
                waiting.delete(check);
                resolve();
            };
            waiting.add(check);
            check();
        });
    }

    // Has it unzipped: null once it is, otherwise what went wrong
    async function waitUntilUnzipped(address: string, setProgress: (fraction: number, status?: WorkStatus | null) => void): Promise<string | null> {
        for (;;) {
            const since = told;
            let response: Response;
            try {
                response = await fetchBefore(address + '?unzip', { headers: { 'Accept': 'application/json' } });
            } catch {
                return texts.connectionLost;
            }
            if (!response.ok)
                return (await response.text()) || fillIn(texts.failedWithStatus, { status: response.status });
            const state: { done: boolean; progress: number; status?: WorkStatus } = await response.json();
            setProgress(state.progress, state.status);
            if (state.done)
                return null;
            // (It was told meanwhile, or is told next: then the folder is asked how it ended, or to be unzipped again, if it was zipped since)
            await untilNotUnzipping(address, since, setProgress);
        }
    }

    // (For the selection's Unzip, which unzips the selected archived folders one after the other)
    window.archiveUnzipping = { waitUntilUnzipped };

    function showOnPage(fraction: number, status?: WorkStatus | null): void {
        const bar = document.getElementById('unzipping-progress')!;
        const percent = Math.round(Math.min(1, Math.max(0, fraction)) * 100);
        bar.setAttribute('aria-valuenow', String(percent));
        bar.querySelector<HTMLElement>('.progress-bar')!.style.width = percent + '%';
        showPending(bar, status);
        if (status)
            document.getElementById('unzipping-detail')!.textContent = describeProgress(status, fraction);
    }

    // ---- The page of an entry in a folder that is being unzipped

    document.addEventListener('DOMContentLoaded', async function () {
        const page = document.getElementById('unzipping');
        if (!page)
            return;
        const bar = document.getElementById('unzipping-progress')!;
        let status: WorkStatus | null = null;
        try {
            status = JSON.parse(page.dataset.status || 'null');
        } catch { }
        showOnPage(Number(bar.getAttribute('aria-valuenow')) / 100, status);
        const failure = await waitUntilUnzipped(page.dataset.address!, showOnPage);
        if (failure === null)
            window.location.reload();
        else
            notify(failure, 'danger');
    });

    // ---- Every request of the page's scripts

    window.fetch = async function (resource, options) {
        let response = await fetchBefore(resource, options);
        // (Each round unzips one folder: one inside it may still have to be after it)
        for (let round = 0; round < 8 && response.status === 503 && response.headers.has(HEADER); round++) {
            const address = response.headers.get(HEADER)!;
            const display = decodeURIComponent(address).replace(/^\//, '');
            const failure = await whileBusy(setProgress => {
                setProgress(0);
                return waitUntilUnzipped(address, setProgress);
            }, { blockPage: true, message: fillIn(texts.unzipping, { entry: display }) });
            if (failure !== null)
                return response;
            response = await fetchBefore(resource, options);
        }
        return response;
    };

    // ---- The bar after an archived folder of the listing that is being zipped (_ArchivedMark): how far it got, as the server tells, until it
    //      is no longer being zipped; then the mark it ended as (GET <folder>?zipping, which answers { state, progress })

    // (The same classes and titles as _ArchivedMark.IconClasses and Title)
    function markOf(state: string, encrypted: boolean): HTMLElement {
        const mark = document.createElement('i');
        const zipped = state === 'zipped';
        mark.className = encrypted
            ? (zipped ? 'fa-solid fa-shield fa-xs ms-1 text-warning' : 'fa-solid fa-shield-halved fa-xs ms-1 text-secondary')
            : (zipped ? 'fa-solid fa-file-zipper fa-xs ms-1 text-primary' : 'fa-regular fa-file-zipper fa-xs ms-1 text-secondary');
        mark.title = encrypted
            ? (zipped ? texts.encryptedZipped : texts.encryptedUnzipped)
            : (zipped ? texts.zipped : texts.unzipped);
        mark.setAttribute('aria-label', mark.title);
        mark.dataset.archivedMark = zipped ? 'zipped' : 'unzipped';
        mark.dataset.encrypted = String(encrypted);
        return mark;
    }

    function showZipping(zipping: HTMLElement, progress: number, status?: WorkStatus): void {
        const bar = zipping.querySelector<HTMLElement>('.progress')!;
        const percent = Math.round(Math.min(1, Math.max(0, progress)) * 100);
        bar.setAttribute('aria-valuenow', String(percent));
        bar.querySelector<HTMLElement>('.progress-bar')!.style.width = percent + '%';
        showPending(bar, status);
        const detail = zipping.querySelector('.archived-zipping-detail');
        if (detail)
            detail.textContent = describeProgress(status, progress);
    }

    // Once it is no longer being zipped: the mark it ended as. (Null: no longer archived; the mark goes. Asking failed, or it is being
    // zipped again: the bar stays as it is, for the next message or page.)
    async function endZipping(zipping: HTMLElement): Promise<void> {
        zipping.dataset.archivedMark = 'ending';
        let state: { state: string | null };
        try {
            const response = await fetchBefore(zipping.dataset.zippingAddress + '?zipping', { headers: { 'Accept': 'application/json' } });
            if (!response.ok)
                return;
            state = await response.json();
        } catch {
            return;
        } finally {
            if (zipping.dataset.archivedMark === 'ending')
                zipping.dataset.archivedMark = 'zipping';
        }
        if (state.state === 'zipping')
            return;
        if (state.state)
            zipping.replaceWith(markOf(state.state, zipping.dataset.encrypted === 'true'));
        else
            zipping.remove();
    }

    waiting.add(function () {
        document.querySelectorAll<HTMLElement>('[data-archived-mark="zipping"]').forEach(function (zipping) {
            const work = workOn(zipping.dataset.zippingAddress!);
            if (work?.state === 'zipping')
                showZipping(zipping, work.progress, work.status);
            else
                void endZipping(zipping);
        });
    });

    // ---- The archive button (ZipHandler): zips what is unzipped now; the page goes out of it, or is loaded again (for the marks)

    // The navbar's zips everything unzipped (POST ?zip); the toolbar's only the folder of the page (POST ?zip=entry)
    onClickOf('zip-button', () => void zipAndLeave('?zip', document.getElementById('zip-button')!));
    onClickOf('zip-entry-button', () => void zipAndLeave('?zip=entry', document.getElementById('zip-entry-button')!));

    // The button spins until the server answered (it answers once the zipping started), then the page goes on, where the folder shows as
    // being zipped
    async function zipAndLeave(query: string, button: HTMLElement): Promise<void> {
        let location: string | null = null;
        setButtonBusy(button, true);
        try {
            const response = await fetchBefore(window.location.pathname + query, {
                method: 'POST',
                headers: { 'RequestVerificationToken': document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value }
            });
            if (!response.ok) {
                setButtonBusy(button, false);
                notify((await response.text()) || fillIn(texts.failedWithStatus, { status: response.status }), 'danger');
                return;
            }
            location = (await response.json()).location;
        } catch {
            setButtonBusy(button, false);
            notify(texts.connectionLost, 'danger');
            return;
        }
        // (Leaving an editor with unsaved changes asks first)
        if (location)
            window.location.assign(location);
        else
            window.location.reload();
    }
})();
