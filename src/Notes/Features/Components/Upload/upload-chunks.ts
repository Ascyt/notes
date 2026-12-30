// Sends one file to the server in chunks (see UploadHandler), for every script that uploads (_Upload.ts, the media of the editor):
//
//   await uploadChunks.uploadFile(file, {
//       directory,   the address of the directory it goes into (e.g. location.pathname of its page)
//       name,        the name it is to get (by default its own)
//       folder,      folders inside the directory to put it into ("assets/clips"), made if they aren't there; optional
//       chunkSize,   bytes per request (from the server, see _Upload.ChunkSize)
//       texts,       the texts of UploadTexts (serverAnswered, networkError)
//       onBytes      optional, called with the number of bytes that arrived, and how far the file is on the server then (fewer than before
//                    if the server has less than was thought)
//       onPhase      optional, called with what it does now: 'sending', 'retrying' (something went wrong, it tries again), 'placing' (all is
//                    sent, the server puts the file in place)
//       unzip,       optional: a .zip or .7z is to be unzipped into a new folder once it is uploaded (in the background, on the server)
//       ownFiles,    optional, with unzip: the names of the app's own files in it that are to come in (only definitions of lists without)
//       signal,      optional AbortSignal: aborting it stops sending (and discards what was sent)
//       resume,      optional { id, offset }: goes on with an upload that was started before, from where the server says it is (offset is
//                    how far it was thought to be)
//       onStarted    optional, called with the id of the upload once the server made it (to go on with it later)
//   })                returns the virtual path the file got, with " (1)" added if the name was taken; throws an Error with the reason (and
//                     its .status, if the server answered). .isRefused says that it is about this file, not about uploading as such.
//
// After anything that went wrong, it asks the server how far the upload got (?upload=<id>&state) and goes on from there: a request can have
// arrived although its answer didn't. What was sent stays on the server when it gives up, to go on with (resume). Not if the server refused
// the file, or no longer has it: then the error's .isDiscarded is true (and .isGone, if it isn't there any more, for no reason that is known).
(function () {
    // How often it is tried without getting any further. The waits between double up to the longest: about a minute in all.
    const MAX_ATTEMPTS = 9;
    const FIRST_WAIT_MS = 500;
    const LONGEST_WAIT_MS = 15000;

    // Answers that say nothing about the file itself: tried again by itself, or once the user did something (logged in again, say)
    const TRIED_AGAIN = [408, 409, 425, 429];
    const ABOUT_THE_USER = [401, 423];

    // How the server says an upload stands: finished (path), or how much of it there is
    interface Standing {
        path?: string;
        received: number;
        placing?: boolean;
    }

    function token(): string {
        return document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
    }

    function failure(message: string, status?: number): UploadError {
        const error: UploadError = new Error(message);
        error.status = status;
        return error;
    }

    // One request about an upload: the answer, or an error with the reason
    async function send(url: string, texts: Texts, body?: Blob, signal?: AbortSignal): Promise<Response> {
        let response: Response;
        try {
            response = await fetch(url, {
                method: 'POST',
                headers: { 'RequestVerificationToken': token(), ...(body ? { 'Content-Type': 'application/octet-stream' } : {}) },
                body,
                signal
            });
        } catch (e) {
            if (signal && signal.aborted)
                throw e;
            throw failure(texts.networkError);
        }
        if (response.ok)
            return response;
        // (The app gives its reasons as text. What a proxy says is a page of its own, and not shown.)
        const isReason = response.status < 500 && (response.headers.get('Content-Type') || '').startsWith('text/plain');
        const reason = isReason ? await response.text().catch(() => '') : '';
        const error = failure(reason || fillIn(texts.serverAnswered, { status: response.status }), response.status);
        error.isRefused = reason !== '' && !ABOUT_THE_USER.includes(response.status);
        throw error;
    }

    async function standingOf(response: Response): Promise<Standing> {
        return response.status === 202 ? await response.json() : { path: await response.text(), received: 0 };
    }

    function wait(milliseconds: number, signal?: AbortSignal): Promise<void> {
        return new Promise(resolve => {
            const timer = setTimeout(resolve, milliseconds);
            signal?.addEventListener('abort', () => {
                clearTimeout(timer);
                resolve();
            }, { once: true });
        });
    }

    // The server makes the id of an upload; it only works for the user who asked for it
    async function startUpload(options: UploadFileOptions): Promise<string> {
        const response = await send(options.directory + '?upload=start' + folderOf(options), options.texts, undefined, options.signal);
        return await response.text();
    }

    const folderOf = (options: UploadFileOptions) => options.folder ? '&folder=' + encodeURIComponent(options.folder) : '';

    async function uploadFile(file: File, options: UploadFileOptions): Promise<string> {
        const { directory, chunkSize, texts, signal, resume } = options;
        let id = resume ? resume.id : '';
        const target = '&name=' + encodeURIComponent(options.name || file.name) + folderOf(options) + (options.unzip ? '&unzip' : '')
            + (options.unzip && options.ownFiles ? '&settings=' + encodeURIComponent(options.ownFiles.join(',')) : '');

        let offset = resume ? resume.offset : 0;
        const arrived = (received: number) => {
            const now = Math.min(received, file.size);
            const bytes = now - offset;
            offset = now;
            if (bytes !== 0)
                options.onBytes?.(bytes, now);
            return bytes > 0;
        };

        // Whether the server has to say how far it is, before anything is sent
        let asks = !!resume;
        let failures = 0;
        for (;;) {
            const end = Math.min(offset + chunkSize, file.size);
            const isLast = end >= file.size;
            try {
                if (!id) {
                    options.onPhase?.('sending');
                    id = await startUpload(options);
                    options.onStarted?.(id);
                    // (Whatever went wrong before was about starting it)
                    asks = false;
                }
                const address = directory + '?upload=' + id;
                let standing: Standing;
                if (asks)
                    standing = await standingOf(await send(address + '&state', texts, undefined, signal));
                else {
                    options.onPhase?.('sending');
                    // (An empty file has its one, empty part)
                    const response = await send(address + target + '&offset=' + offset + (isLast ? '&last&size=' + file.size : ''),
                        texts, file.slice(offset, end), signal);
                    standing = isLast ? await standingOf(response) : { received: end };
                }

                if (standing.path !== undefined) {
                    arrived(file.size);
                    return standing.path;
                }
                if (standing.placing) {
                    // (The server answers once it is done, or after a while)
                    arrived(file.size);
                    options.onPhase?.('placing');
                    asks = true;
                    failures = 0;
                    continue;
                }
                if (arrived(standing.received))
                    failures = 0;
                else if (!asks)
                    throw failure(texts.networkError); // (sent, but not there)
                asks = false;
            } catch (e) {
                const error = e as UploadError;
                if (signal && signal.aborted) {
                    if (id)
                        abort(directory, id);
                    throw error;
                }
                if (error.status === 410)
                    error.isGone = error.isDiscarded = true;
                // (409 for a part: sent again, or the server has less than was thought. For the state: what it was refused for.)
                const isTriedAgain = error.status === undefined || error.status >= 500
                    || (TRIED_AGAIN.includes(error.status) && !(asks && error.status === 409));
                if (isTriedAgain && ++failures < MAX_ATTEMPTS) {
                    options.onPhase?.('retrying');
                    asks = true;
                    await wait(Math.min(FIRST_WAIT_MS * 2 ** (failures - 1), LONGEST_WAIT_MS), signal);
                    continue;
                }
                error.isRefused = error.isRefused && !isTriedAgain && !error.isGone;
                if (error.isRefused) {
                    error.isDiscarded = true;
                    if (id)
                        abort(directory, id);
                }
                throw error;
            }
        }
    }

    function abort(directory: string, id: string): void {
        fetch(directory + '?upload=' + id + '&abort', { method: 'POST', headers: { 'RequestVerificationToken': token() } }).catch(() => { });
    }

    window.uploadChunks = { uploadFile, abort };
})();
