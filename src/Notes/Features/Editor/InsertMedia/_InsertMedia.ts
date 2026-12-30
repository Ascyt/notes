// Putting a file into a markdown file (_InsertMedia.cshtml): the toolbar's button opens the dialog, and so does a file pasted or dropped
// into either editor (with that file chosen already). The file is uploaded to the path of the dialog, relative to the markdown file (folders
// that aren't there are made by the server), and a link to it is written where the cursor was, which shows the file itself if the switch for it
// is on: an image, video or audio file (![name](path), see MarkdownMedia), or a markdown file ([name](path:inplace)). Otherwise, and for
// anything else, it is only linked ([name](path)).
(function () {
    type MediaKind = 'image' | 'video' | 'audio';

    const texts = textsOf('insert-media-texts');
    const monacoElement = document.getElementById('editor')!;

    // The parts of the dialog while it is open, and what the server says with it (bind)
    let modalElement: HTMLElement;
    let chunkSize: number;
    let defaultFolder: string;
    let newFileName: string;
    let fileDirectory: string[]; // the names of the directories the markdown file is in, from the root
    let fileInput: HTMLInputElement;
    let preview: HTMLElement;
    let pathInput: HTMLInputElement;
    let inPlaceSwitch: HTMLInputElement;
    let isInPlaceWanted: boolean;        // what the switch was last set to
    let inPlaceHelp: HTMLElement;
    let inPlaceHelpText: string; // what the switch does
    let progress: HTMLElement;
    let statusText: HTMLElement;
    let bar: HTMLElement;
    let errorBox: HTMLElement;
    let cancelButton: HTMLButtonElement;
    let confirmButton: HTMLButtonElement;

    let chosen: File | null = null;      // the file of the dialog
    let queue: File[] = [];         // further files that were dropped at once, each gets the dialog after this one
    let isUploading = false;
    let previewUrl: string | null = null;

    // ---- The file and its path ----

    const pad = (number: number) => String(number).padStart(2, '0');

    // The name newFileName gives at the time (NewNameFormat.Apply on the server, which checked the format): {yyyy} and the others are
    // replaced, {{ and }} are a brace
    function applyNameFormat(format: string, time: Date): string {
        const parts: Record<string, string> = {
            yyyy: String(time.getFullYear()), yy: pad(time.getFullYear() % 100), MM: pad(time.getMonth() + 1), dd: pad(time.getDate()),
            HH: pad(time.getHours()), mm: pad(time.getMinutes()), ss: pad(time.getSeconds())
        };
        return format.replace(/\{\{|\}\}|\{(\w+)\}/g, (match, name: string | undefined) => name === undefined ? match[0] : parts[name] ?? match);
    }

    // What a pasted image is called by the browser ("image.png") says nothing, so it is named as new files are (newFileName), with its own
    // extension in place of theirs
    function nameFor(file: File, isPasted: boolean): string {
        const extension = /\.[^./]+$/.exec(file.name)?.[0] ?? (file.type.includes('/') ? '.' + file.type.split('/')[1].split('+')[0] : '');
        if (!isPasted || (file.name && !/^image\.\w+$/i.test(file.name)))
            return file.name || 'file' + extension;
        return applyNameFormat(newFileName, new Date()).replace(/\.[^.]+$/, '') + extension;
    }

    // Another file keeps the folder that is in the field, with the new name
    function choose(file: File | null, isPasted: boolean): void {
        chosen = file;
        const folder = pathInput.value.includes('/') ? pathInput.value.slice(0, pathInput.value.lastIndexOf('/') + 1) : defaultFolder;
        pathInput.value = file ? folder + nameFor(file, isPasted) : '';
        showPreview(file);
        updateInPlace();
        errorBox.hidden = true;
    }

    const isMarkdown = (path: string) => /\.md$/i.test(path);

    // For a file that can't be shown in place, the switch is off and says so instead of what it does. It is as it was again for the next file
    function updateInPlace(): void {
        const canBeShown = !chosen || kindOf(chosen) !== null || isMarkdown(pathInput.value.trim());
        inPlaceSwitch.disabled = isUploading || !canBeShown;
        inPlaceSwitch.checked = canBeShown && isInPlaceWanted;
        inPlaceHelp.textContent = canBeShown ? inPlaceHelpText : texts.onlyLinked;
        inPlaceSwitch.parentElement!.dataset.disabledReason = canBeShown ? '' : texts.onlyLinked;
    }

    function showPreview(file: File | null): void {
        if (previewUrl)
            URL.revokeObjectURL(previewUrl);
        previewUrl = null;
        preview.replaceChildren();
        const kind = file ? kindOf(file) : null;
        preview.hidden = !kind;
        if (!file || !kind)
            return;
        previewUrl = URL.createObjectURL(file);
        const element = kind === 'image' ? document.createElement('img') : document.createElement(kind);
        element.src = previewUrl;
        if (element instanceof HTMLImageElement)
            element.alt = '';
        else
            element.controls = true;
        preview.appendChild(element);
    }

    // What the preview shows of it: by its type, as the browser knows it. SVG isn't shown as an image (see MediaTypes), so it is linked.
    function kindOf(file: File): MediaKind | null {
        const type = file.type;
        if (type.startsWith('image/') && type !== 'image/svg+xml')
            return 'image';
        if (type.startsWith('video/'))
            return 'video';
        if (type.startsWith('audio/'))
            return 'audio';
        return null;
    }

    // The path of the field as names from the root: relative to the markdown file, or to the root if it starts with "/". Throws the reason
    // if it can't be used.
    function resolve(path: string): string[] {
        const names = path.startsWith('/') ? [] : [...fileDirectory];
        for (const name of path.split('/')) {
            if (name === '' || name === '.')
                continue;
            if (name === '..') {
                if (names.length === 0)
                    throw new Error(texts.outsideOfTheApp);
                names.pop();
            } else
                names.push(name);
        }
        if (path.endsWith('/') || names.length === 0)
            throw new Error(texts.noFileName);
        return names;
    }

    const encodeName = (name: string) => encodeURIComponent(name).replace(/[()]/g, c => '%' + c.charCodeAt(0).toString(16).toUpperCase());

    // The address of the uploaded file, relative to the markdown file
    function relativeLink(virtualPath: string): string {
        const names = virtualPath.split('/').filter(Boolean);
        let shared = 0;
        while (shared < fileDirectory.length && shared < names.length - 1 && fileDirectory[shared] === names[shared])
            shared++;
        const up = fileDirectory.length - shared;
        const rest = names.slice(shared).map(encodeName).join('/');
        return (up === 0 ? './' : '../'.repeat(up)) + rest;
    }

    // ---- The editors ----

    // Replaces what is selected in the editor that is shown (the cursor's place if nothing is) with the text, as typing would (so it can be
    // undone, and the page sees the change)
    function insertIntoEditor(text: string): boolean {
        if (shownEditor.isSimple()) {
            const { start, end } = simpleEditor.getSelection();
            const cursor = start + text.length;
            simpleEditor.apply({ edits: [{ from: start, to: end, text }], selection: { start: cursor, end: cursor } });
            return true;
        }
        const editor = window.editor;
        if (!editor)
            return false;
        const selection = editor.getSelection()!;
        editor.executeEdits('insert-media', [{ range: selection, text, forceMoveMarkers: true }]);
        editor.pushUndoStop();
        editor.focus();
        return true;
    }

    function markdownFor(file: File, virtualPath: string, isInPlace: boolean): string {
        const fileName = virtualPath.split('/').pop()!;
        const label = fileName.replace(/\.[^.]+$/, '').replace(/[\\\[\]]/g, c => '\\' + c);
        const isMedia = kindOf(file) !== null;
        return (isInPlace && isMedia ? '!' : '') + '[' + label + '](' + relativeLink(virtualPath)
            + (isInPlace && !isMedia && isMarkdown(fileName) ? ':inplace' : '') + ')';
    }

    // ---- The dialog ----

    function setBusy(busy: boolean): void {
        isUploading = busy;
        progress.hidden = !busy;
        for (const control of [fileInput, pathInput, cancelButton, confirmButton])
            control.disabled = busy;
        updateInPlace();
    }

    function showError(message: string): void {
        errorBox.textContent = message;
        errorBox.hidden = false;
    }

    async function open(file: File | null, isPasted: boolean): Promise<void> {
        if (isUploading)
            return;
        await openDialog('insert-media', {
            button: document.getElementById('insert-media-button') ?? undefined,
            prepare: function (dialog) {
                bind(dialog);
                choose(file, isPasted);
                showInField(file);
            }
        });
    }

    // The field shows the file that was pasted or dropped
    function showInField(file: File | null): void {
        if (file && window.DataTransfer) {
            try {
                const transfer = new DataTransfer();
                transfer.items.add(file);
                fileInput.files = transfer.files;
            } catch {
            }
        }
    }

    function close(): void {
        bootstrap.Modal.getOrCreateInstance(modalElement).hide();
    }

    // Opens the dialog for the files one after the other
    function openFor(files: File[], isPasted: boolean): void {
        if (files.length === 0)
            return;
        queue = files.slice(1);
        void open(files[0], isPasted);
    }

    // The dialog that was fetched
    function bind(dialog: HTMLElement): void {
        const part = <T extends HTMLElement>(id: string) => dialog.querySelector<T>('#insert-media-' + id)!;
        modalElement = dialog;
        chunkSize = Number(dialog.dataset.chunkSize);
        defaultFolder = dialog.dataset.defaultFolder!;
        newFileName = dialog.dataset.newFileName!;
        fileDirectory = dialog.dataset.filePath!.split('/').filter(Boolean).slice(0, -1);
        fileInput = part('file');
        preview = part('preview');
        pathInput = part('path');
        inPlaceSwitch = part('in-place');
        isInPlaceWanted = inPlaceSwitch.checked;
        inPlaceHelp = part('in-place-help');
        inPlaceHelpText = inPlaceHelp.textContent!;
        progress = part('progress');
        statusText = part('status');
        bar = part('bar');
        errorBox = part('error');
        cancelButton = part('cancel');
        confirmButton = part('confirm');

        modalElement.addEventListener('shown.bs.modal', function () {
            (chosen ? pathInput : fileInput).focus();
            if (chosen) {
                // The name is what is most likely changed
                const start = pathInput.value.lastIndexOf('/') + 1;
                const end = pathInput.value.lastIndexOf('.');
                pathInput.setSelectionRange(start, end > start ? end : pathInput.value.length);
            }
        });
        modalElement.addEventListener('hidden.bs.modal', function () {
            showPreview(null);
            if (queue.length > 0)
                openFor(queue, false);
        });

        fileInput.addEventListener('change', () => choose(fileInput.files?.[0] ?? null, false));
        pathInput.addEventListener('input', updateInPlace);
        inPlaceSwitch.addEventListener('change', () => { isInPlaceWanted = inPlaceSwitch.checked; });
        cancelButton.addEventListener('click', function () {
            queue = [];
            close();
        });

        part('form').addEventListener('submit', async function (e) {
            e.preventDefault();
            if (isUploading)
                return;
            errorBox.hidden = true;
            if (!chosen) {
                showError(texts.noFileChosen);
                return;
            }

            let names: string[];
            try {
                names = resolve(pathInput.value.trim());
            } catch (error) {
                showError((error as Error).message);
                return;
            }

            // Sent to the deepest directory that the markdown file and the path share, which is there; the rest are the folders the server makes
            const name = names.pop()!;
            let shared = 0;
            while (shared < fileDirectory.length && shared < names.length && fileDirectory[shared] === names[shared])
                shared++;
            const directory = '/' + names.slice(0, shared).map(encodeURIComponent).join('/');

            const file = chosen;
            setBusy(true);
            bar.style.width = '0';
            statusText.textContent = fillIn(texts.uploading, { name });
            let done = 0;
            try {
                const virtualPath = await uploadChunks.uploadFile(file, {
                    directory,
                    name,
                    folder: names.slice(shared).join('/'),
                    chunkSize,
                    texts,
                    onBytes: bytes => {
                        done += bytes;
                        bar.style.width = (file.size === 0 ? 100 : done / file.size * 100) + '%';
                    }
                });
                setBusy(false);
                close();
                if (!insertIntoEditor(markdownFor(file, virtualPath, inPlaceSwitch.checked)))
                    notify(texts.noEditor, 'warning');
            } catch (error) {
                setBusy(false);
                showError(fillIn(texts.failed, { name, reason: (error as Error).message }));
            }
        });
    }

    function warnBeforeUnload(e: BeforeUnloadEvent): void {
        if (isUploading)
            e.preventDefault();
    }
    window.addEventListener('beforeunload', warnBeforeUnload);

    onClickOf('insert-media-button', () => void open(null, false));

    // ---- Pasting and dropping into the editors ----

    // Only what is nothing but files: copied cells of a spreadsheet, for instance, come as text and as a picture, and the text is meant
    const filesOf = (transfer: DataTransfer | null): File[] => transfer && [...transfer.types].includes('Files') && ![...transfer.types].includes('text/plain')
        ? [...transfer.files] : [];

    // Captured before the editor sees them, which would insert the file's name or nothing
    for (const element of [monacoElement, simpleEditor.element]) {
        element.addEventListener('paste', function (e) {
            const files = filesOf(e.clipboardData);
            if (files.length === 0)
                return;
            e.preventDefault();
            e.stopPropagation();
            openFor(files, true);
        }, true);

        element.addEventListener('dragover', function (e) {
            if (!e.dataTransfer || ![...e.dataTransfer.types].includes('Files'))
                return;
            e.preventDefault(); // a drop target, instead of the browser opening the file
            e.stopPropagation();
            e.dataTransfer.dropEffect = 'copy';
        }, true);

        element.addEventListener('drop', function (e) {
            if (!e.dataTransfer || ![...e.dataTransfer.types].includes('Files'))
                return;
            e.preventDefault();
            e.stopPropagation();
            // The link goes where the file was dropped
            if (element === monacoElement && window.editor) {
                const target = window.editor.getTargetAtClientPoint(e.clientX, e.clientY);
                if (target && target.position)
                    window.editor.setPosition(target.position);
            } else if (element === simpleEditor.element) {
                const target = simpleEditor.view.posAtCoords({ x: e.clientX, y: e.clientY });
                if (target !== null)
                    simpleEditor.select(target, target);
            }
            // Dropped directories can't be read as files, so they are skipped
            const files = [...e.dataTransfer.items]
                .filter(item => item.kind === 'file' && !(item.webkitGetAsEntry && item.webkitGetAsEntry()?.isDirectory))
                .map(item => item.getAsFile())
                .filter((file): file is File => file !== null);
            openFor(files, false);
        }, true);
    }
})();
