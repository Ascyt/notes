// Finds the files of what was picked or dropped, each with the directories it is in (window.uploadFiles):
//
//   ofInput(input)            of a file input, also one that picks a directory (webkitdirectory)
//   ofDrop(dataTransfer)      of a drop, with all that is in the directories among it (called in the event: what was dropped is gone after it)
//   leaveOut(files, names)    without those of directories that can't be uploaded, as they, or a directory they are in, have one of the names
(function () {
    const directoryOf = (path: string) => path.split('/').slice(0, -1).filter(name => name !== '').join('/');

    const ofInput = (input: HTMLInputElement): PickedFile[] =>
        [...input.files!].map(file => ({ file, folder: directoryOf(file.webkitRelativePath || '') }));

    const fileOf = (entry: FileSystemFileEntry) => new Promise<File>((resolve, reject) => entry.file(resolve, reject));

    async function entriesOf(directory: FileSystemDirectoryEntry): Promise<FileSystemEntry[]> {
        const reader = directory.createReader();
        const entries: FileSystemEntry[] = [];
        for (;;) {
            // (Some at a time, until there are no more)
            const some = await new Promise<FileSystemEntry[]>((resolve, reject) => reader.readEntries(resolve, reject));
            if (some.length === 0)
                return entries;
            entries.push(...some);
        }
    }

    async function filesIn(entry: FileSystemEntry): Promise<PickedFile[]> {
        if (entry.isFile)
            return [{ file: await fileOf(entry as FileSystemFileEntry), folder: directoryOf(entry.fullPath) }];
        const files: PickedFile[] = [];
        for (const inner of await entriesOf(entry as FileSystemDirectoryEntry))
            files.push(...await filesIn(inner));
        return files;
    }

    async function ofDrop(dataTransfer: DataTransfer): Promise<PickedFile[]> {
        const dropped = [...dataTransfer.items].filter(item => item.kind === 'file')
            .map(item => ({ entry: item.webkitGetAsEntry?.(), file: item.getAsFile() }));
        const files: PickedFile[] = [];
        for (const { entry, file } of dropped) {
            if (entry?.isDirectory)
                files.push(...await filesIn(entry));
            else if (file)
                files.push({ file, folder: '' });
        }
        return files;
    }

    function leaveOut(files: PickedFile[], names: string[]): PickedFile[] {
        const leftOut = new Set(names);
        return files.filter(({ file, folder }) => folder === ''
            || ![...folder.split('/'), file.name].some(name => leftOut.has(name.toLowerCase())));
    }

    window.uploadFiles = { ofInput, ofDrop, leaveOut };
})();
