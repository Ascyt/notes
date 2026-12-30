// Uploads the files of the dialog (window.uploadQueue.run), several at once: each is compared with the file of its name that is there, and sent
// if it isn't the same (upload-chunks.ts). What becomes of each is written into it (state, error, id, offset).
//
// The deepest are sent first (docs/development/storage-operations.md, Uploads): where only the lowest directories are archived, one that has
// directories with files in it would otherwise be archived as a whole as soon as a file of its own is there.
(function () {
    const AT_ONCE = 3;
    const MAX_REFUSED = 20;

    // Where it ends up, in the directory it is uploaded into ("" is that itself): an archive that is unzipped, in a directory of its own
    const placeOf = (item: UploadItem) =>
        (item.unzip ? (item.folder ? item.folder + '/' : '') + item.name.replace(/\.[^.]+$/, '') : item.folder || '').toLowerCase();

    // The directories around a place: "a/b" is in "a", which is in ""
    function around(place: string): string[] {
        const names = place === '' ? [] : place.split('/');
        return names.map((_, length) => names.slice(0, length).join('/'));
    }

    // The files that are left in the order they are sent, and which of them have to wait
    function orderOf(items: UploadItem[], queue: UploadItem[]) {
        const depth = (item: UploadItem) => around(placeOf(item)).length;
        const waiting = [...queue].sort((a, b) => depth(b) - depth(a));
        // For each directory: how many files are still to come somewhere below it, and whether one is there
        const toCome = new Map<string, number>();
        const hasSome = new Set<string>();
        for (const item of waiting)
            for (const directory of around(placeOf(item)))
                toCome.set(directory, (toCome.get(directory) || 0) + 1);
        for (const item of items.filter(item => item.state !== 'todo'))
            around(placeOf(item)).forEach(directory => hasSome.add(directory));

        const mayStart = (item: UploadItem) => hasSome.has(placeOf(item)) || !toCome.get(placeOf(item));
        return {
            isEmpty: () => waiting.length === 0,
            // The next one that doesn't have to wait for one that is on its way
            take(): UploadItem | undefined {
                const index = waiting.findIndex(mayStart);
                return index < 0 ? undefined : waiting.splice(index, 1)[0];
            },
            again: (item: UploadItem) => waiting.unshift(item),
            ended(item: UploadItem): void {
                for (const directory of around(placeOf(item))) {
                    toCome.set(directory, toCome.get(directory)! - 1);
                    if (item.state !== 'todo')
                        hasSome.add(directory);
                }
            }
        };
    }

    const addressOf = (directory: string, folder: string) =>
        (directory === '/' ? '' : directory) + '/' + folder.split('/').map(encodeURIComponent).join('/');

    const hex = (buffer: ArrayBuffer) => [...new Uint8Array(buffer)].map(b => b.toString(16).padStart(2, '0')).join('');

    // Whether files are there already, the same
    function comparison({ directory, chunkSize, signal }: UploadQueueOptions) {
        const hashesOf = (address: string, name: string, size: number) => fetch(
            address + '?hashes=' + encodeURIComponent(name) + '&size=' + size + '&piece=' + chunkSize, { headers: { 'Accept': 'application/json' }, signal });

        // Whether the directories weren't there when the first file of each was looked for: then none of its files is
        const missing = new Map<string, Promise<boolean>>();
        function isMissing(folder: string): Promise<boolean> {
            const key = folder.toLowerCase();
            if (!missing.has(key)) {
                const asked = hashesOf(addressOf(directory, folder), 'x', 0).then(response => response.status === 404);
                missing.set(key, asked);
                // (The connection was lost: asked again for the next file)
                asked.catch(() => missing.delete(key));
            }
            return missing.get(key)!;
        }

        // Piece by piece (the browser can't hash a large file in one go). Without the browser's hashing (a page that isn't https), or if the
        // server can't tell, it is uploaded (and gets a number if the name is taken).
        return async function (item: UploadItem, looksAgain: boolean): Promise<boolean> {
            if (!(window.crypto && crypto.subtle))
                return false;
            let answer: { hashes?: string[] };
            try {
                if (item.folder && !looksAgain && await isMissing(item.folder))
                    return false;
                const response = await hashesOf(item.folder ? addressOf(directory, item.folder) : directory, item.name, item.size);
                if (!response.ok)
                    return false;
                answer = await response.json();
            } catch (e) {
                if (signal.aborted)
                    throw e;
                return false;
            }
            const pieces = Math.max(1, Math.ceil(item.size / chunkSize));
            if (!Array.isArray(answer.hashes) || answer.hashes.length !== pieces)
                return false;
            for (let i = 0; i < pieces; i++) {
                const piece = item.file!.slice(i * chunkSize, Math.min((i + 1) * chunkSize, item.size));
                const digest = hex(await crypto.subtle.digest('SHA-256', await piece.arrayBuffer()));
                if (signal.aborted)
                    throw new DOMException('Aborted', 'AbortError');
                if (digest !== answer.hashes[i])
                    return false;
            }
            return true;
        };
    }

    async function run(items: UploadItem[], options: UploadQueueOptions): Promise<void> {
        const { signal, onChange } = options;
        const order = orderOf(items, items.filter(item => item.state === 'todo' && item.file));
        const isThereAlready = comparison(options);
        const startedOver = new Set<UploadItem>();
        const running: UploadStep[] = [];
        let refused = 0;
        let isStopped = false;
        let waiting: (() => void)[] = [];

        async function send(item: UploadItem, step: UploadStep): Promise<void> {
            if (!item.id && await isThereAlready(item, startedOver.has(item))) {
                item.state = 'skipped';
                return;
            }
            step.phase = 'sending';
            onChange(running);
            await uploadChunks.uploadFile(item.file!, {
                directory: options.directory,
                folder: item.folder,
                chunkSize: options.chunkSize,
                texts: options.texts,
                unzip: item.unzip,
                ownFiles: options.ownFiles.filter(name => item.ownFiles?.includes(name)),
                signal,
                resume: item.id ? { id: item.id, offset: item.offset } : null,
                onStarted: id => {
                    item.id = id;
                    item.offset = 0;
                    onChange(running);
                },
                onBytes: (_, offset) => {
                    item.offset = offset;
                    onChange(running);
                },
                onPhase: phase => {
                    step.phase = phase;
                    onChange(running);
                }
            });
            item.state = 'done';
        }

        // Whether it is to be begun again
        function failed(item: UploadItem, error: UploadError): boolean {
            // Nothing of it is on the server any more: it starts from the beginning. Otherwise Upload (or continuing later) goes on from where it
            // is.
            if (error.isDiscarded) {
                item.id = null;
                item.offset = 0;
            }
            // Not refused, only gone: started over by itself, once. It may be in place already, which comparing finds out.
            if (error.isGone && !startedOver.has(item)) {
                startedOver.add(item);
                return true;
            }
            item.error = error.message;
            // What is wrong with one file doesn't stop the others; anything else would go wrong for each of them
            if (!error.isRefused || ++refused >= MAX_REFUSED)
                isStopped = true;
            return false;
        }

        async function work(): Promise<void> {
            while (!isStopped && !signal.aborted && !order.isEmpty()) {
                const item = order.take();
                if (!item) {
                    await new Promise<void>(resolve => waiting.push(resolve));
                    continue;
                }
                const step: UploadStep = { item, phase: 'comparing' };
                running.push(step);
                onChange(running);
                let isBegunAgain = false;
                try {
                    await send(item, step);
                } catch (e) {
                    if (!signal.aborted)
                        isBegunAgain = failed(item, e as UploadError);
                }
                if (isBegunAgain)
                    order.again(item);
                else
                    order.ended(item);
                running.splice(running.indexOf(step), 1);
                const woken = waiting;
                waiting = [];
                woken.forEach(wake => wake());
                onChange(running);
            }
        }

        await Promise.all(Array.from({ length: AT_ONCE }, work));
    }

    window.uploadQueue = { run };
})();
