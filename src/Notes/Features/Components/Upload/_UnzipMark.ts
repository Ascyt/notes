// The bars after uploaded archives of the listing that are being unzipped (_UnzipMark.cshtml): how it goes, as the server tells it (the
// live message 'uploadUnzips': those being unzipped and those that ended lately, each { directory, name, state, status, folder, leftOut,
// ownFilesLeftOut, error }), until it ended. Unzipped: the page is loaded again, where the archive is a folder now (unless a dialog is open: then once it
// closes). Failed: the bar becomes the red mark. No longer told of (it was cancelled, or the archive is gone): the bar goes.
(function () {
    const texts = textsOf('unzip-mark-texts');

    // What the server tells about the unzipping of an archive
    interface UnzippingState {
        directory: string;
        name: string;
        state: 'unzipping' | 'failed' | 'unzipped' | string;
        /** How far it got, while it is being unzipped. */
        status: WorkStatus | null;
        folder?: string;
        leftOut: number;
        /** Why any of the settings in it that were to come in were left out. */
        ownFilesLeftOut: string[];
        error?: string;
    }

    let reloadPending = false;
    function reloadWhenFree(): void {
        if (reloadPending)
            return;
        reloadPending = true;
        const reload = () => window.location.reload();
        const open = document.querySelector('.modal.show');
        if (open)
            open.addEventListener('hidden.bs.modal', reload, { once: true });
        else
            reload();
    }

    function failedMark(error: string | undefined): HTMLElement {
        const mark = document.createElement('i');
        mark.className = 'fa-solid fa-circle-exclamation fa-xs ms-1 text-danger';
        mark.title = fillIn(texts.couldNotUnzip, { reason: error || '' });
        mark.setAttribute('aria-label', mark.title);
        mark.dataset.unzipFailed = 'true';
        return mark;
    }

    function show(mark: HTMLElement, state: UnzippingState | undefined): void {
        const name = mark.dataset.unzippingName!;
        if (state?.state === 'unzipping') {
            if (state.status) {
                showStatus(mark.querySelector<HTMLElement>('.progress')!, state.status);
                const detail = mark.querySelector<HTMLElement>('.upload-unzipping-detail')!;
                detail.textContent = describeStep(state.status);
                detail.title = describeProgress(state.status);
            }
            return;
        }
        if (state?.state === 'failed')
            mark.replaceWith(failedMark(state.error));
        else if (state?.state === 'unzipped') {
            mark.removeAttribute('data-unzipping-name');
            const folder = (state.folder || '').split('/').pop();
            notifyAfterNavigation(fillIn(texts.unzippedInto, { name, folder: folder ?? '' }));
            if (state.leftOut > 0)
                notifyAfterNavigation(fillIn(texts.leftOutOfArchive, { count: state.leftOut, name }), 'warning');
            for (const message of state.ownFilesLeftOut)
                notifyAfterNavigation(message, 'warning');
            reloadWhenFree();
        } else
            mark.remove();
    }

    live.on('uploadUnzips', function (data) {
        const states = data as UnzippingState[];
        document.querySelectorAll<HTMLElement>('[data-unzipping-name]').forEach(function (mark) {
            const directory = mark.dataset.unzippingDirectory!.toLowerCase();
            const name = mark.dataset.unzippingName!.toLowerCase();
            show(mark, states.find(state => state.directory.toLowerCase() === directory && state.name.toLowerCase() === name));
        });
    });
})();
