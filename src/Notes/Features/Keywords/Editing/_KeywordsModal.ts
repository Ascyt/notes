// The dialog of the keywords of an entry (_KeywordsModal.cshtml), from its button in the toolbar. Each of its parts has a small code editor,
// whatever the option `editor` says: it completes and checks what is typed. (Only where the site left its script out, it is a text field.) Below
// the keywords is how they are written in a file. Save sends the parts that were changed (POST ?keyword-parts), and the server says what is wrong by
// the part it is in.
(function () {
    interface KeywordsPart {
        key: string;
        text: string;
        schema: string | null;
        skeleton: string | null;
    }

    interface KeywordsDialogOptions {
        parts: KeywordsPart[];
        isReadOnly: boolean;
        namePrefix: string;
        needsBrackets: boolean;
        monacoPath: string;
        editorScript: string | null;
    }

    /** A text field or a code editor. */
    interface TextEditor {
        value(): string;
        focus(): void;
        dispose(): void;
    }

    interface ShownPart {
        part: KeywordsPart;
        section: HTMLElement;
        canChange: boolean;
        editor: TextEditor | null;
    }

    const uriOf = (key: string) => `inmemory://app/keywords/${key}.json`;
    // (How the lines end, and what is around the value, is nothing that would be saved)
    const normalized = (text: string) => text.replace(/\r\n/g, '\n').trim();
    const withoutSpace = (text: string) => text.replace(/\s/g, '');
    /** What the editor of a part starts with: a skeleton to fill in where nothing is set. */
    const startOf = ({ part, canChange }: ShownPart) => part.text === '' && canChange ? part.skeleton ?? '' : part.text;
    // (The skeleton alone is still nothing)
    const isChanged = (part: KeywordsPart, text: string) => normalized(text) !== part.text
        && !(part.text === '' && part.skeleton !== null && withoutSpace(text) === withoutSpace(part.skeleton));

    onClickOf('keywords-button', async function () {
        const button = document.getElementById('keywords-button')!;
        const focusedBefore = document.activeElement;
        const dialog = await openDialog('keywords', { button, prepare: element => bind(element, button) });
        dialog?.addEventListener('hidden.bs.modal', function () {
            (focusedBefore instanceof HTMLElement && focusedBefore !== document.body && focusedBefore.isConnected ? focusedBefore : button).focus();
        });
    });

    function bind(dialog: HTMLElement, button: HTMLElement): void {
        const options: KeywordsDialogOptions = JSON.parse(dialog.querySelector('[data-options]')!.textContent!);
        const texts = textsOf('keywords-texts');
        const saveButton = dialog.querySelector<HTMLButtonElement>('[data-save]');
        const shown: ShownPart[] = options.parts.map(part => ({
            part, section: dialog.querySelector<HTMLElement>(`[data-part="${part.key}"]`)!, canChange: !options.isReadOnly && part.schema !== null,
            editor: null
        }));
        let isClosed = false;
        let isSaved = false;
        let restoreJsonChecks: (() => void) | null = null;

        const changedParts = () => shown.filter(({ editor, part, canChange }) => canChange && editor && isChanged(part, editor.value()));
        const hasUnsaved = () => !isSaved && changedParts().length > 0;

        function update(): void {
            if (saveButton)
                setButtonDisabled(saveButton, hasUnsaved() ? null : texts.nothingToSave);
            const keywords = shown.find(({ part }) => part.key === 'keywords');
            if (keywords)
                showNames(keywords.section, keywords.editor?.value() ?? keywords.part.text, options);
        }

        async function makeEditors(): Promise<void> {
            const isTextField = !await hasCodeEditor(options.editorScript);
            for (const item of shown) {
                const element = item.section.querySelector<HTMLElement>('[data-editor]');
                if (!element || isClosed)
                    continue;
                const editor = isTextField ? textField(element, item, update) : await codeEditor(element, item);
                if (isClosed)
                    editor.dispose();
                else
                    item.editor = editor;
            }
            update();
            if (!isClosed)
                shown.find(({ canChange }) => canChange)?.editor?.focus();
        }

        async function codeEditor(element: HTMLElement, item: ShownPart): Promise<TextEditor> {
            const { part, canChange } = item;
            const start = startOf(item);
            const editor = await createEditor(element, {
                basePath: options.monacoPath,
                value: start,
                language: 'json',
                uri: uriOf(part.key),
                isSmall: true,
                readOnly: !canChange,
                readOnlyMessage: texts.readOnlyHint,
                onBeforeCreate: monaco => { restoreJsonChecks ??= checkJson(monaco, options.parts); }
            });
            editor.onDidChangeModelContent(update);
            if (start !== part.text)
                editor.setPosition(editor.getModel()!.getPositionAt(placeToWriteIn(start)));
            return {
                value: () => editor.getValue(),
                focus: () => editor.focus(),
                dispose() {
                    editor.getModel()?.dispose();
                    editor.dispose();
                }
            };
        }

        function showProblem(item: ShownPart, problem: string | undefined): void {
            const box = item.section.querySelector<HTMLElement>('[data-problem]')!;
            box.textContent = problem ?? '';
            box.hidden = problem === undefined;
        }

        async function save(): Promise<void> {
            const changed = changedParts();
            if (changed.length === 0)
                return;
            const sent = Object.fromEntries(changed.map(({ part, editor }) => [part.key, editor!.value()]));
            let response: Response | undefined; // undefined: the server wasn't reached
            setButtonBusy(saveButton!, true);
            try {
                response = await fetch(window.location.pathname + '?keyword-parts', {
                    method: 'POST',
                    headers: {
                        'RequestVerificationToken': dialog.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify(sent)
                });
            } catch {
                response = undefined;
            } finally {
                setButtonBusy(saveButton!, false);
            }

            const isJson = response?.headers.get('Content-Type')?.startsWith('application/json');
            if (response?.ok) {
                const { hasSome, warning }: { hasSome: boolean; warning: string | null } = await response.json();
                showSettingsInUse(button, hasSome);
                isSaved = true;
                bootstrap.Modal.getOrCreateInstance(dialog).hide();
                notify(warning ?? texts.saved, warning ? 'warning' : 'success');
            } else if (response && isJson) {
                const { problems }: { problems: Record<string, string> } = await response.json();
                for (const item of changed)
                    showProblem(item, problems[item.part.key]);
                notify(texts.notValid, 'danger');
                changed.find(({ part }) => part.key in problems)?.section.scrollIntoView({ block: 'nearest' });
            } else
                notify(await response?.text() || fillIn(texts.saveFailed, { status: response?.status ?? 'network error' }), 'danger');
        }

        saveButton?.addEventListener('click', () => void save());
        // With nothing to save Save does nothing, but the browser's own "save page" is never what is meant
        dialog.addEventListener('keydown', function (e) {
            if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 's')
                e.preventDefault();
        });

        const askBeforeLeaving = (e: Event) => {
            if (hasUnsaved())
                e.preventDefault();
        };
        window.addEventListener('beforeunload', askBeforeLeaving);
        dialog.addEventListener('hide.bs.modal', function (e) {
            if (hasUnsaved() && !window.confirm(texts.leaveUnsaved))
                e.preventDefault();
        });
        dialog.addEventListener('hidden.bs.modal', function () {
            isClosed = true;
            window.removeEventListener('beforeunload', askBeforeLeaving);
            for (const { editor } of shown)
                editor?.dispose();
            restoreJsonChecks?.();
        });

        // The list of usable keywords is the last thing in the dialog, so what comes into it would be out of sight
        const usable = dialog.querySelector<HTMLDetailsElement>('[data-usable]');
        const showUsable = () => { if (usable!.open) usable!.scrollIntoView({ block: 'nearest' }); };
        usable?.addEventListener('toggle', showUsable);
        usable?.addEventListener('htmx:afterSettle', function () {
            showUsable();
            void loadCards(dialog);
        });

        update();
        // (Once it is there: Monaco measures what it is put into, and the dialog takes the focus when it is shown)
        dialog.addEventListener('shown.bs.modal', () => void makeEditors(), { once: true });
    }

    /** Where the cursor starts in a skeleton: between its first quotes with nothing in them, or at the end of its second line. */
    function placeToWriteIn(skeleton: string): number {
        const quotes = skeleton.indexOf('""');
        return quotes >= 0 ? quotes + 1 : skeleton.indexOf('\n', skeleton.indexOf('\n') + 1);
    }

    function textField(element: HTMLElement, item: ShownPart, onChange: () => void): TextEditor {
        const start = startOf(item);
        const field = document.createElement('textarea');
        field.className = 'font-monospace';
        field.spellcheck = false;
        field.autocapitalize = 'off';
        field.readOnly = !item.canChange;
        field.setAttribute('aria-labelledby', element.getAttribute('aria-labelledby')!);
        field.value = start;
        if (start !== item.part.text)
            field.setSelectionRange(placeToWriteIn(start), placeToWriteIn(start));
        field.addEventListener('input', onChange);
        element.append(field);
        return { value: () => field.value, focus: () => field.focus(), dispose: () => field.remove() };
    }

    // The script of the code editor is only on the pages that have one. Whether it is there now
    async function hasCodeEditor(address: string | null): Promise<boolean> {
        if (typeof window.createEditor === 'function' || address === null)
            return typeof window.createEditor === 'function';
        await loadScript(address);
        return typeof window.createEditor === 'function';
    }

    /** Done as well where it couldn't be loaded. */
    function loadScript(address: string): Promise<void> {
        return new Promise(resolve => {
            const script = Object.assign(document.createElement('script'), { src: address });
            script.addEventListener('load', () => resolve());
            script.addEventListener('error', () => resolve());
            document.head.append(script);
        });
    }

    let cardsLoading: Promise<void> | null = null;

    // The cards of the entries in the list of usable keywords (reference-cards.ts), for a page that has no rendered file
    async function loadCards(dialog: HTMLElement): Promise<void> {
        const needed = dialog.querySelector('[data-cards]')?.textContent;
        if (!needed || cardsLoading || window.markdownRendering)
            return;
        const { styles, scripts }: { styles: string[]; scripts: string[] } = JSON.parse(needed);
        cardsLoading = (async function () {
            for (const href of styles)
                document.head.append(Object.assign(document.createElement('link'), { rel: 'stylesheet', href }));
            // (In this order: each uses the one before)
            for (const address of scripts)
                await loadScript(address);
        })();
        await cardsLoading;
    }

    // The schemas complete and check what is typed. How JSON is checked is the same for all editors of the page (that of a file may be behind the
    // dialog), so it is put back after: what is returned does that
    function checkJson(monaco: MonacoApi, parts: KeywordsPart[]): () => void {
        const defaults = monaco.languages.json.jsonDefaults;
        const before = defaults.diagnosticsOptions;
        defaults.setDiagnosticsOptions({
            validate: true,
            allowComments: true,
            comments: 'ignore',
            trailingCommas: 'error',
            schemas: parts.filter(part => part.schema !== null)
                .map(part => ({ uri: uriOf(part.key + '-schema'), fileMatch: [uriOf(part.key)], schema: JSON.parse(part.schema!) }))
        });
        return () => defaults.setDiagnosticsOptions(before);
    }

    // ---- The keywords as they are written in a file

    function showNames(section: HTMLElement, text: string, options: KeywordsDialogOptions): void {
        const names = namesIn(text, options);
        if (names === null)
            return; // (in the middle of typing: those from before stay)
        const line = section.querySelector<HTMLElement>('[data-names]')!;
        line.hidden = names.length === 0;
        line.querySelector('span')!.replaceChildren(...names.flatMap(function (name) {
            const code = document.createElement('code');
            code.textContent = name;
            return [code, ' '];
        }));
    }

    /** Null if the text isn't valid JSON (with comments). */
    function namesIn(text: string, { namePrefix, needsBrackets }: KeywordsDialogOptions): string[] | null {
        // (Strings are matched too, so that what looks like a comment in one stays)
        const withoutComments = text.replace(/"(?:[^"\\]|\\.)*"|\/\/[^\n]*|\/\*[\s\S]*?\*\//g, match => match[0] === '"' ? match : ' ');
        let keywords: unknown;
        try {
            keywords = withoutComments.trim() === '' ? [] : JSON.parse(withoutComments);
        } catch {
            return null;
        }
        if (!Array.isArray(keywords))
            return [];
        return keywords.filter(keyword => typeof keyword?.name === 'string' && keyword.name !== '').map(function (keyword) {
            const inherits = keyword.inherit !== false;
            const name = (inherits ? namePrefix : '') + keyword.name;
            // (Punctuation at the end is taken for that of the sentence otherwise)
            const inBrackets = (keyword.requireExplicitTag ?? (inherits && needsBrackets)) === true || /[.,;!]$/.test(name);
            return inBrackets ? `<${name}>` : name;
        });
    }
})();
