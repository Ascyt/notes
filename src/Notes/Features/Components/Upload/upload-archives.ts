// Looks into an archive before it is uploaded (window.uploadArchives.ownFilesIn): which of the app's own files (what is set for its
// directories) are in it, for the boxes of the upload dialog. An archive has its index at its end, and the server reads that
// (?upload=settings, ArchiveIndexes): sent are the first bytes and the end of the file, more of it if the server says that the index begins
// further up. What can't be found out counts as all of them being there, so that nothing is left out unasked.
(function () {
    const HEAD_BYTES = 32;
    const FIRST_TAIL_BYTES = 256 * 1024;
    const MAX_TAIL_BYTES = 16 * 1024 * 1024; // ArchiveIndexes.MaxBytes
    const MAX_REQUESTS = 5;

    async function ownFilesIn(file: File, directory: string, all: string[]): Promise<string[]> {
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        let from = Math.max(Math.min(HEAD_BYTES, file.size), file.size - FIRST_TAIL_BYTES);
        try {
            for (let i = 0; i < MAX_REQUESTS && file.size - from <= MAX_TAIL_BYTES; i++) {
                const response = await fetch(directory + '?upload=settings&name=' + encodeURIComponent(file.name) + '&size=' + file.size + '&from=' + from, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token, 'Content-Type': 'application/octet-stream' },
                    body: new Blob([file.slice(0, HEAD_BYTES), file.slice(from)])
                });
                if (!response.ok)
                    return all;
                const answer: { ownFiles?: string[]; from?: number } = await response.json();
                if (answer.ownFiles)
                    return answer.ownFiles;
                from = answer.from!;
            }
        } catch {
            // (No connection, or the file can't be read any more: uploading it says so)
        }
        return all;
    }

    window.uploadArchives = { ownFilesIn };
})();
