// The list of the upload dialog (window.uploadList.render): a row for each file, and one for each directory with all that is in it.
(function () {
    function tag(text: string, kind: string, title?: string): HTMLElement {
        const tag = document.createElement('span');
        tag.className = 'badge text-bg-' + kind + ' ms-2';
        tag.textContent = text;
        if (title)
            tag.title = title;
        return tag;
    }

    // What became of the files of the row, if anything did
    function tagsOf(items: UploadItem[], texts: Texts): HTMLElement[] {
        const failed = items.filter(item => item.error);
        const there = items.filter(item => item.state !== 'todo');
        const tags: HTMLElement[] = [];
        if (there.length === items.length)
            tags.push(there.every(item => item.state === 'skipped') ? tag(texts.alreadyThere, 'secondary') : tag(texts.done, 'success'));
        else if (items.some(item => item.state === 'todo' && !item.file))
            tags.push(tag(texts.pickAgain, 'warning'));
        if (failed.length > 0)
            tags.push(tag(items.length === 1 ? texts.failedTag : fillIn(texts.failedTagMany, { count: failed.length }), 'danger', failed[0].error));
        return tags;
    }

    // The box of an archive that is still to be uploaded: unzipped once uploaded, or not
    function unzipBox(item: UploadItem, id: string, options: UploadListOptions): HTMLElement {
        const check = document.createElement('span');
        check.className = 'form-check m-0 small text-nowrap';
        const box = document.createElement('input');
        box.type = 'checkbox';
        box.className = 'form-check-input upload-unzip-one';
        box.id = id;
        box.checked = item.unzip;
        box.disabled = options.isUploading;
        box.setAttribute('aria-label', fillIn(options.texts.unzipOneLabel, { name: item.name }));
        box.addEventListener('change', function () {
            item.unzip = box.checked;
            options.onUnzipChanged();
        });
        const label = document.createElement('label');
        label.className = 'form-check-label';
        label.htmlFor = id;
        label.textContent = options.texts.unzipOne;
        check.append(box, label);
        return check;
    }

    function row(name: string, items: UploadItem[], isDirectory: boolean, index: number, options: UploadListOptions): HTMLElement {
        const { texts } = options;
        const row = document.createElement('li');
        row.className = 'list-group-item d-flex justify-content-between align-items-center gap-2';

        const left = document.createElement('span');
        left.className = 'text-break';
        if (isDirectory) {
            const icon = document.createElement('i');
            icon.className = 'fa-solid fa-folder me-2';
            icon.setAttribute('aria-hidden', 'true');
            left.append(icon);
            row.dataset.directory = name;
        }
        left.append(name, ...tagsOf(items, texts));

        const right = document.createElement('span');
        right.className = 'd-flex align-items-center gap-2';
        if (!isDirectory && options.isUnzippable(items[0]))
            right.append(unzipBox(items[0], 'upload-unzip-' + index, options));

        const size = document.createElement('span');
        size.className = 'text-secondary small text-end';
        const there = items.filter(item => item.state !== 'todo').length;
        const count = !isDirectory ? ''
            : (there > 0 && there < items.length ? fillIn(texts.filesOfMany, { count: there, total: items.length })
                : items.length === 1 ? texts.filesOne : fillIn(texts.filesMany, { count: items.length })) + ', ';
        size.textContent = count + formatSize(items.reduce((sum, item) => sum + item.size, 0));

        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'btn btn-sm p-0 text-secondary';
        remove.title = texts.remove;
        remove.setAttribute('aria-label', texts.remove);
        remove.disabled = options.isUploading;
        remove.innerHTML = '<i class="fa-solid fa-xmark"></i>';
        remove.addEventListener('click', () => options.onRemove(items));

        right.append(size, remove);
        row.append(left, right);
        return row;
    }

    function render(list: HTMLElement, items: UploadItem[], options: UploadListOptions): void {
        // (In the order they came: a directory where its first file is)
        const rows = new Map<string, { name: string; items: UploadItem[]; isDirectory: boolean }>();
        items.forEach(function (item, index) {
            const directory = item.folder ? item.folder.split('/')[0] : '';
            const key = directory ? 'directory/' + directory : 'file/' + index;
            const known = rows.get(key);
            if (known)
                known.items.push(item);
            else
                rows.set(key, { name: directory || item.name, items: [item], isDirectory: directory !== '' });
        });
        list.replaceChildren(...[...rows.values()].map((of, index) => row(of.name, of.items, of.isDirectory, index, options)));
    }

    window.uploadList = { render };
})();
