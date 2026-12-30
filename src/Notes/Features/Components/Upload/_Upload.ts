// Uploading to the current directory (_Upload.cshtml): the pickers, the drop target, and the dialog, which the Upload button of the toolbar opens
// to ask for files or a directory, and which then has the list (upload-list.ts) and the progress. The size of the chunks, what is left out of directories, and why nothing may be uploaded here (if so),
// come from the server as data- attributes of the picker. The files are sent by upload-queue.ts, which leaves out those that are there already.
//
// Archives that are ticked are unzipped by the server once they are uploaded (in the background: the listing shows a bar for each).
// While it runs, the upload is kept in the browser's storage (upload-operation.ts), so that it can be continued after the tab was closed:
// the files are picked again then, and what was there already, or half sent, is not sent again.
(function () {
    const input = document.getElementById('upload-input') as HTMLInputElement;
    const directoryInput = document.getElementById('upload-directory-input') as HTMLInputElement;
    const canPickDirectories = 'webkitdirectory' in directoryInput;
    const CHUNK_SIZE = Number(input.dataset.chunkSize);
    // While it runs, what is shown and kept is brought up to date this often (there can be thousands of files)
    const SHOWN_EVERY_MS = 200;
    const KEPT_EVERY_MS = 1000;
    const texts = textsOf('upload-texts');
    const operations = window.uploadOperation || null; // (only for those logged in, who are the only ones who can upload)
    const directory = window.location.pathname;

    const overlay = document.getElementById('upload-drop-overlay')!;

    // The parts of the dialog while it is open (bind)
    let modalElement: HTMLElement;
    let list: HTMLElement;
    let progress: HTMLElement;
    let statusText: HTMLElement;
    let bar: HTMLElement;
    let detail: HTMLElement;
    let errorBox: HTMLElement;
    let choice: HTMLElement;
    let addMoreButton: HTMLButtonElement;
    let addDirectoryButton: HTMLButtonElement;
    let pickDirectoryAgainButton: HTMLElement;
    let leftOutNote: HTMLElement;
    let cancelButton: HTMLElement;
    let confirmButton: HTMLButtonElement;
    let unzipField: HTMLElement;
    let ownFilesPart: HTMLElement;
    let unzipAll: HTMLInputElement | null = null;
    let resumeNote: HTMLElement;

    function bind(dialog: HTMLElement): void {
        const part = <T extends HTMLElement>(id: string) => dialog.querySelector<T>('#upload-' + id)!;
        modalElement = dialog;
        list = part('list');
        progress = part('progress');
        statusText = part('status');
        bar = part('bar');
        detail = part('detail');
        errorBox = part('error');
        addMoreButton = part('add-more');
        addDirectoryButton = part('add-directory');
        choice = part('choice');
        const chooseFilesButton = part('choose-files');
        const chooseDirectoryButton = part('choose-directory');
        chooseDirectoryButton.hidden = !canPickDirectories;
        pickDirectoryAgainButton = part('pick-directory-again');
        leftOutNote = part('left-out');
        cancelButton = part('cancel');
        confirmButton = part('confirm');
        unzipField = part('unzip-field');
        unzipAll = part<HTMLInputElement>('unzip-all');
        ownFilesPart = part('own-files');
        resumeNote = part('resume-note');

        unzipAll.addEventListener('change', function () {
            for (const item of archivesToDo())
                item.unzip = unzipAll!.checked;
            render();
        });
        for (const button of [chooseFilesButton, addMoreButton, part('pick-again')])
            button.addEventListener('click', () => input.click());
        for (const button of [chooseDirectoryButton, addDirectoryButton, pickDirectoryAgainButton])
            button.addEventListener('click', () => directoryInput.click());
        cancelButton.addEventListener('click', function () {
            if (isUploading) {
                controller!.abort();
                return;
            }
            // (Without files, one that is kept is another that didn't finish)
            if (items.length > 0)
                discardStored();
            empty();
            closeModal();
        });
        confirmButton.addEventListener('click', () => void upload());
        dialog.addEventListener('shown.bs.modal', function () {
            if (items.length === 0)
                chooseFilesButton.focus();
        });
        dialog.addEventListener('hidden.bs.modal', () => unzipAll = null);
        render();
    }

    // What can be unzipped (UploadedArchives.FormatOf)
    const isArchive = (name: string) => /\.(zip|7z)$/i.test(name);
    // (Those in directories stay files: a directory is uploaded as it is)
    const isUnzippable = (item: UploadItem) => item.state === 'todo' && !item.folder && isArchive(item.name);

    // The files of the dialog, in order
    let items: UploadItem[] = [];
    let leftOut = 0; // how many files of directories can't be uploaded
    let isUploading = false;
    let controller: AbortController | null = null; // stops the upload (Cancel)
    let release = () => { }; // lets go of the upload in the storage (upload-operation.ts)
    const disabledReason = input.dataset.uploadDenied || null; // nothing may be uploaded here

    const archivesToDo = () => items.filter(isUnzippable);

    function itemOf({ file, folder }: PickedFile): UploadItem {
        const archives = archivesToDo();
        // A new archive is ticked, unless the others are all unticked
        const unzip = !folder && isArchive(file.name) && (archives.length === 0 || archives.some(item => item.unzip));
        return { file, name: file.name, folder, size: file.size, lastModified: file.lastModified, unzip, state: 'todo', id: null, offset: 0 };
    }

    // ---- What the archives say about their directories: looked for in each before it is uploaded, for its boxes in the dialog

    const allOwnFiles = (input.dataset.ownFiles || '').split('/');
    const looksInto = new Set<UploadItem>();

    function lookIntoArchives(): void {
        for (const item of items.filter(item => isUnzippable(item) && item.file && !item.ownFiles && !looksInto.has(item))) {
            looksInto.add(item);
            void uploadArchives.ownFilesIn(item.file!, directory, allOwnFiles).then(names => {
                item.ownFiles = names;
                looksInto.delete(item);
                if (unzipAll !== null)
                    render();
            });
        }
    }

    // Shows the boxes of the kinds that are in those that are unzipped
    function updateOwnFiles(): void {
        ownFileChoices.show(ownFilesPart, new Set(archivesToDo().filter(item => item.unzip).flatMap(item => item.ownFiles ?? [])));
        // (While they are looked into, nothing is uploaded: the boxes would come too late)
        confirmButton.disabled = isUploading || looksInto.size > 0 || !items.some(item => item.state === 'todo' && item.file);
    }

    function empty(): void {
        items = [];
        leftOut = 0;
    }

    // What is kept of it in the storage: all but the files themselves
    const stored = (): StoredUpload => ({ directory, files: items.map(({ file, error, ownFiles, ...rest }) => rest) });

    function persist(): void {
        if (operations)
            operations.save(stored());
    }

    function render(): void {
        uploadList.render(list, items, {
            texts,
            isUploading,
            isUnzippable,
            onUnzipChanged() {
                updateUnzipAll();
                updateOwnFiles();
            },
            onRemove(removed) {
                const gone = new Set(removed);
                items = items.filter(item => !gone.has(item));
                // (What the server has of them is of no use now)
                for (const item of removed)
                    if (item.id && item.state === 'todo')
                        uploadChunks.abort(directory, item.id);
                if (items.length === 0) {
                    discardStored();
                    empty();
                    closeModal();
                    return;
                }
                if (operations && operations.load())
                    persist();
                render();
            }
        });
        const isEmpty = items.length === 0;
        choice.hidden = !isEmpty;
        addMoreButton.hidden = confirmButton.hidden = isEmpty;
        addDirectoryButton.hidden = isEmpty || !canPickDirectories;
        unzipField.hidden = archivesToDo().length === 0;
        unzipAll!.disabled = isUploading;
        updateUnzipAll();
        ownFilesPart.toggleAttribute('inert', isUploading);
        updateOwnFiles();
        const missing = items.filter(item => item.state === 'todo' && !item.file);
        resumeNote.hidden = missing.length === 0;
        pickDirectoryAgainButton.hidden = !canPickDirectories || !missing.some(item => item.folder);
        leftOutNote.hidden = leftOut === 0;
        leftOutNote.textContent = fillIn(texts.leftOutOfDirectory, { count: leftOut });
    }

    // The box above the archives: ticked if all are, a dash if some are
    function updateUnzipAll(): void {
        const archives = archivesToDo();
        const ticked = archives.filter(item => item.unzip).length;
        unzipAll!.checked = archives.length > 0 && ticked === archives.length;
        unzipAll!.indeterminate = ticked > 0 && ticked < archives.length;
    }

    // While it uploads, only Cancel can be used (and not by Escape, which is too easily pressed): the dialog can't be closed otherwise
    function setBusy(busy: boolean): void {
        isUploading = busy;
        progress.hidden = !busy;
        addMoreButton.disabled = addDirectoryButton.disabled = busy;
        if (busy)
            cancelButton.removeAttribute('key');
        else
            cancelButton.setAttribute('key', 'Escape');
        render();
    }

    function showErrors(messages: string[]): void {
        errorBox.replaceChildren(...messages.map(message => {
            const line = document.createElement('div');
            line.textContent = message;
            return line;
        }));
        errorBox.hidden = false;
    }

    // What is done first now, the bar of the whole upload, and under it how far it got, in files and bytes
    function showProgress(queue: UploadItem[], running: readonly UploadStep[]): void {
        const finished = queue.filter(item => item.state !== 'todo').length;
        const total = queue.reduce((sum, item) => sum + item.size, 0);
        const done = queue.reduce((sum, item) => sum + (item.state === 'todo' ? item.offset : item.size), 0);
        if (running.length > 0) {
            const { item, phase } = running[0];
            const text = { comparing: texts.comparing, sending: texts.uploading, retrying: texts.retrying, placing: texts.placing }[phase];
            statusText.textContent = fillIn(text, { name: item.name, number: Math.min(finished + 1, queue.length), count: queue.length });
        }
        const fraction = total === 0 ? 1 : Math.min(1, done / total);
        bar.style.width = fraction * 100 + '%';
        detail.textContent = describeProgress({
            phase: 'uploading', step: 1, steps: 1, fraction, files: finished, totalFiles: queue.length, bytes: done, totalBytes: total
        });
    }

    // At once, then no more often than that; always once more after the last call
    function throttled(everyMs: number, action: () => void): { run(): void; stop(): void } {
        let timer: number | null = null;
        let isDue = false;
        const next = () => {
            timer = null;
            if (isDue)
                run();
        };
        function run(): void {
            isDue = timer !== null;
            if (isDue)
                return;
            action();
            timer = window.setTimeout(next, everyMs);
        }
        return {
            run,
            stop() {
                if (timer !== null)
                    clearTimeout(timer);
                timer = null;
                isDue = false;
            }
        };
    }

    // Shows the files there are now, or asks for some: in the dialog, which is fetched first if it isn't open
    async function openModal(): Promise<void> {
        const isOpen = unzipAll !== null;
        if (!await openDialog('upload', { button: document.getElementById('upload-button')!, prepare: bind })) {
            items = items.filter(item => item.state !== 'todo' || !item.file); // (nothing shows that they are still there)
            return;
        }
        if (isOpen) {
            errorBox.hidden = true;
            render();
        }
    }

    function closeModal(): void {
        bootstrap.Modal.getOrCreateInstance(modalElement).hide();
    }

    function discardStored(): void {
        if (operations && operations.load())
            operations.discard(stored());
    }

    function addFiles(found: PickedFile[]): void {
        if (isUploading || found.length === 0)
            return;
        if (disabledReason) {
            notify(disabledReason, 'warning');
            return;
        }
        const files = uploadFiles.leaveOut(found, (input.dataset.leftOut || '').split('/'));
        leftOut += found.length - files.length;
        if (files.length === 0 && items.length === 0) {
            notify(fillIn(texts.leftOutOfDirectory, { count: leftOut }), 'warning');
            leftOut = 0;
            return;
        }

        // Those there are, by what makes them the same: also of an upload that is continued, whose files are picked again (the time they were
        // changed only decides between two of those)
        const keyOf = (name: string, folder: string | undefined, size: number) => (folder || '') + '/' + name + '/' + size;
        const known = new Map<string, UploadItem[]>();
        for (const item of items) {
            const key = keyOf(item.name, item.folder, item.size);
            known.set(key, [...known.get(key) || [], item]);
        }
        for (const picked of files) {
            const { file, folder } = picked;
            const same = known.get(keyOf(file.name, folder, file.size)) || [];
            const missing = same.filter(item => item.state === 'todo' && !item.file);
            const again = missing.find(item => item.lastModified === file.lastModified) || missing[0];
            if (again)
                again.file = file;
            else if (!same.some(item => item.lastModified === file.lastModified)) // (picked twice)
                items.push(itemOf(picked));
        }
        lookIntoArchives();
        void openModal();
    }

    async function upload(): Promise<void> {
        if (isUploading || looksInto.size > 0)
            return;
        const queue = items.filter(item => item.state === 'todo' && item.file);
        if (queue.length === 0)
            return;

        for (const item of items)
            delete item.error;
        errorBox.hidden = true;
        controller = new AbortController();
        const signal = controller.signal;
        let running: readonly UploadStep[] = [];
        const showing = throttled(SHOWN_EVERY_MS, () => {
            showProgress(queue, running);
            render();
        });
        const keeping = throttled(KEPT_EVERY_MS, persist);
        setBusy(true);
        showProgress(queue, running);
        persist();
        release = operations ? operations.hold(stored) : () => { };

        await uploadQueue.run(items, {
            directory,
            chunkSize: CHUNK_SIZE,
            texts,
            signal,
            ownFiles: ownFileChoices.ticked(ownFilesPart),
            onChange(now) {
                running = now;
                showing.run();
                keeping.run();
            }
        });

        showing.stop();
        keeping.stop();
        const uploaded = items.filter(item => item.state === 'done').length;
        const skipped = items.filter(item => item.state === 'skipped').length;
        const count = uploaded + skipped;
        if (signal.aborted) {
            cancelled(uploaded);
            return;
        }

        const failed = items.filter(item => item.error);
        if (failed.length > 0) {
            persist();
            release();
            setBusy(false);
            const there = count === 0 ? '' : count === 1 ? texts.alreadyUploadedOne : fillIn(texts.alreadyUploadedMany, { count });
            showErrors(failed.map((item, index) => fillIn(texts.failed, {
                name: (item.folder ? item.folder + '/' : '') + item.name,
                reason: item.error!,
                uploaded: index === failed.length - 1 ? there : ''
            })));
            return;
        }

        release();
        if (operations)
            operations.clear();
        window.removeEventListener('beforeunload', warnBeforeUnload);
        notifyAfterNavigation(skipped === 0 ? (count === 1 ? texts.uploadedOne : fillIn(texts.uploadedMany, { count }))
            : uploaded === 0 ? fillIn(texts.nothingNew, { count })
            : fillIn(texts.uploadedWithSkipped, { count, skipped }));
        window.location.reload();
    }

    // Stopped by Cancel: what was uploaded stays, the rest (and what the server had of the file that was being sent) is discarded
    function cancelled(uploaded: number): void {
        release();
        setBusy(false);
        discardStored();
        empty();
        closeModal();
        const message = fillIn(texts.cancelled, {
            uploaded: uploaded === 0 ? '' : uploaded === 1 ? texts.alreadyUploadedOne : fillIn(texts.alreadyUploadedMany, { count: uploaded })
        });
        if (uploaded === 0) {
            notify(message, 'info');
            return;
        }
        window.removeEventListener('beforeunload', warnBeforeUnload);
        notifyAfterNavigation(message, 'info');
        window.location.reload();
    }

    function warnBeforeUnload(e: BeforeUnloadEvent): void {
        if (isUploading)
            e.preventDefault();
    }
    window.addEventListener('beforeunload', warnBeforeUnload);

    onClickOf('upload-button', () => void openModal());
    for (const picker of [input, directoryInput])
        picker.addEventListener('change', function () {
            const files = uploadFiles.ofInput(picker);
            picker.value = ''; // so that picking the same file again fires another change event
            addFiles(files);
        });

    // ---- Continuing an upload that didn't finish (upload-operation.ts asked, and opened this directory for it)

    function resume(): void {
        const operation = operations && operations.load();
        if (!operation || operation.directory !== directory)
            return;
        if (disabledReason) {
            notify(disabledReason, 'warning');
            return;
        }
        items = operation.files.map(file => ({ ...file, file: null }));
        void openModal();
    }
    document.addEventListener('DOMContentLoaded', function () {
        if (operations && operations.takeResume() === directory)
            resume();
    });
    window.addEventListener('notes-upload-resume', function () {
        operations!.takeResume();
        resume();
    });

    // ---- Drag and drop anywhere on the page

    const hasFiles = (e: DragEvent) => Boolean(e.dataTransfer && [...e.dataTransfer.types].includes('Files'));
    let dragDepth = 0;

    window.addEventListener('dragenter', function (e) {
        if (!hasFiles(e))
            return;
        e.preventDefault();
        if (++dragDepth === 1 && !isUploading && !disabledReason)
            overlay.hidden = false;
    });
    window.addEventListener('dragover', function (e) {
        if (hasFiles(e))
            e.preventDefault(); // marks the page as a drop target; also stops the browser from opening the file
    });
    window.addEventListener('dragleave', function (e) {
        if (hasFiles(e) && --dragDepth <= 0) {
            dragDepth = 0;
            overlay.hidden = true;
        }
    });
    window.addEventListener('drop', function (e) {
        if (!hasFiles(e))
            return;
        e.preventDefault();
        dragDepth = 0;
        overlay.hidden = true;

        if (isUploading)
            return;
        // (Those in directories are looked for, which takes a moment with many)
        uploadFiles.ofDrop(e.dataTransfer!).then(files => {
            if (files.length === 0)
                notify(texts.nothingInIt, 'warning');
            addFiles(files);
        }, () => notify(texts.cantBeRead, 'warning'));
    });
})();
