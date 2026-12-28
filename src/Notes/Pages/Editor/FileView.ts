// The editor of a text file: the code editor (Monaco, see editor.ts) or the simple one for phones (CodeMirror, see simple-editor.ts), saving, and
// what the components of the page (rename) ask of it. What the page knows about the file comes from #file-editor-options.
// The toolbar's buttons run saveFile(), toggleSimpleView() and indentSimpleView(outdent), which are also there for other scripts; the
// views (and the preview) share where the file is scrolled to (file-scroll-memory.ts). Which editor it opens in and whether auto-save is on are
// the options `editor` and `autoSave` (page-options.ts), which the buttons save as local preferences. With auto-save on (the default)
// the file is edited live (live-editing.ts): every change is sent as it is made, others' changes come in, and Save is hidden. With it off, what is typed is a private draft until Save, which names the version of the text it was made on and is
// refused if the file was changed meanwhile (FileVersions.cs). Either way, what isn't saved yet is kept in the browser (a draft per file) and
// restored when the file is opened again (privately, with auto-save off until it is turned on by hand; or discarded), so leaving the page
// loses nothing and asks nothing.
(function () {
    interface FileEditorOptions {
        canWrite: boolean;
        contents: string;
        language: string;
        monacoPath: string;
        readOnlyMessage: string;
        suggestsWords: boolean;
        version: number;
        isTranslation: boolean;
        references: ColoredReference[];
    }

    // A file's changes that aren't saved yet, kept in the browser: the text they were made on (and its version), and the text with them
    interface Draft {
        baseText: string;
        baseVersion: number;
        text: string;
    }

    const DRAFT_KEY = 'notes.draft:' + window.location.pathname;
    const DRAFT_DELAY_MS = 300;
    const LF = 0; // Monaco's EndOfLineSequence
    const options: FileEditorOptions = JSON.parse(document.getElementById('file-editor-options')!.textContent!);
    const canWrite = options.canWrite; // otherwise the editor is read-only and Save stays disabled
    const texts = textsOf('editor-texts');
    const monacoElement = document.getElementById('editor')!;
    const simpleElement = simpleEditor.element;
    const viewButton = document.getElementById('simple-view-button')!;
    const saveButton = document.getElementById('save-button')!;
    const normalize = (text: string) => text.replace(/\r\n?/g, '\n');

    let monacoEditor: MonacoCodeEditor | null = null;  // only there once Monaco has loaded, which it does only when it is shown (it is a lot to load on a phone)
    let monacoLoading: Promise<MonacoCodeEditor> | null = null;
    let useSimple = pageOptions.value('editor') === 'simple';
    let savedValue = normalize(options.contents); // what the file is, as far as this page knows (line breaks as \n, as in the simple editor)
    let savedVersion = options.version;           // and its version, which a save names
    // ?autosave=true or ?draft=false (the ways to the current state of a file that couldn't be saved): the page shows the file as it is, not a draft
    const usesDraft = canWrite && addressParameter('autosave') !== 'true' && addressParameter('draft') !== 'false';
    let draftUnstorable = false; // the browser didn't keep the draft (full, blocked): then leaving the page asks again
    let isDirty = false;
    let isSaving = false;
    let restoresMonacoScroll = false; // the page opens with the code editor, and the address leads to no place in it
    let monacoScroller: SourceScroller | null = null;
    let tracksMonacoScroll = false;
    const simpleScroller = sourceScrollers.ofSimple(simpleEditor);
    let liveSession: LiveEditing | null = null; // while auto-save is on
    let applyingRemote = false;                 // a change that came from the server is being put in: it isn't sent back
    // The versions of the code editor's text that such changes made: Monaco may tell of a change after it is made (while it tells of
    // another), when the flag above is down again
    const remoteVersions = new Set<number>();

    // A draft from when the file was last left: shown instead, as made on the text it was made on. It stays private: auto-save doesn't
    // start (whatever its option says) until its button is clicked, which merges it with the file as it is now; Save
    // refuses if the file changed since. The message offers to discard it until it is edited, saved or sent
    const draft = usesDraft ? readDraft() : null;
    const initialText = draft ? draft.text : options.contents;
    let dismissDraftOffer: (() => void) | null = null;
    let discarding = false; // the draft is thrown away and the page loaded again: nothing is kept on the way out
    if (draft) {
        savedValue = draft.baseText;
        savedVersion = draft.baseVersion;
        dismissDraftOffer = notify(texts.draftRestored, 'info', { sticky: true, action: { text: texts.discardDraft, onClick: discardDraft } });
    }

    simpleEditor.setText(initialText);
    // Enter goes on with a list (markdown-lists.ts)
    const continuesLists = canWrite && options.language === 'markdown';
    if (continuesLists)
        markdownLists.bindToSimple(simpleEditor);

    // The names of parameters are compared ignoring case, as the server does
    function addressParameter(name: string): string | null {
        return [...new URLSearchParams(window.location.search)].find(([key]) => key.toLowerCase() === name)?.[1] ?? null;
    }

    // ---- Drafts ----

    function readDraft(): Draft | null {
        try {
            const stored = localStorage.getItem(DRAFT_KEY);
            const parsed = stored ? JSON.parse(stored) as Draft : null;
            return parsed && typeof parsed.text === 'string' && typeof parsed.baseText === 'string' && parsed.text !== parsed.baseText
                ? parsed
                : null;
        } catch {
            return null;
        }
    }

    // What isn't saved: with auto-save, what the server hasn't confirmed; without, what differs from what was last saved
    function unsavedDraft(): Draft | null {
        const text = normalize(currentValue());
        const baseText = liveSession ? liveSession.confirmedText() : savedValue;
        if (text === baseText && !(liveSession && liveSession.hasPending()))
            return null;
        return { baseText, baseVersion: liveSession ? TextOperation.hash(baseText) : savedVersion, text };
    }

    function writeDraft(): void {
        if (!usesDraft || discarding)
            return;
        const unsaved = unsavedDraft();
        try {
            if (unsaved)
                localStorage.setItem(DRAFT_KEY, JSON.stringify(unsaved));
            else
                localStorage.removeItem(DRAFT_KEY);
            draftUnstorable = false;
        } catch {
            draftUnstorable = unsaved !== null;
        }
    }

    // Not on every key: a moment after the last one, and when the page is left
    let draftTimer: number | undefined;
    function writeDraftSoon(): void {
        clearTimeout(draftTimer);
        draftTimer = window.setTimeout(writeDraft, DRAFT_DELAY_MS);
    }
    window.addEventListener('pagehide', writeDraft);

    // The file as it is now, as a page loaded now shows it (the text that is edited live, if it is)
    function discardDraft(): void {
        discarding = true;
        clearTimeout(draftTimer);
        try {
            localStorage.removeItem(DRAFT_KEY);
        } catch {
        }
        window.location.reload();
    }

    // The draft was edited, saved or sent: discarding it is no longer what the message is about
    function endDraftOffer(): void {
        if (!dismissDraftOffer)
            return;
        dismissDraftOffer();
        dismissDraftOffer = null;
    }

    // ---- In a peek over this page (peek.ts)

    if (canWrite && options.language === 'markdown') {
        window.renderUnsaved = function (as) {
            writeDraft();
            const unsaved = liveSession ? null : unsavedDraft(); // (with auto-save the server has it)
            if (!unsaved)
                return null;
            const rendering = renderOnServer(unsaved.text, as);
            rendering.catch(() => { }); // (the page in the peek says so)
            return rendering;
        };
    }

    async function renderOnServer(text: string, as: 'render' | 'commonMark'): Promise<string> {
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        const response = await fetch(window.location.pathname + '?' + as, {
            method: 'POST',
            headers: { 'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8' },
            body: text
        });
        if (!response.ok)
            throw new Error(as === 'commonMark' && response.status === 422 ? await response.text() : '');
        return response.text();
    }

    // The file as Markdown for elsewhere, opened from its editor: with what isn't saved there. Not the saved text first, which would be taken
    // for what is in the editor.
    async function showUnsavedTranslation(answer: Promise<string>): Promise<void> {
        const elements = [simpleElement, monacoElement];
        for (const element of elements)
            element.style.visibility = 'hidden';
        try {
            const text = await answer;
            savedValue = normalize(text); // (nothing that leaving the page would lose)
            simpleEditor.setText(text); // (the code editor takes it from there if it isn't made yet)
            monacoEditor?.setValue(text);
        } catch (e) {
            notify((e as Error).message || texts.unsavedNotTranslated, 'danger', { sticky: true });
        } finally {
            for (const element of elements)
                element.style.visibility = '';
        }
    }

    // The editor in the peek started from the draft of this one, and left its own (or saved it): that is what this page goes on with, rather
    // than writing its older text over it
    window.continueFromPeek = function () {
        if (liveSession || !usesDraft)
            return false;
        const own = unsavedDraft();
        const kept = readDraft();
        if (own?.text === kept?.text && own?.baseVersion === kept?.baseVersion)
            return false;
        discarding = true;
        clearTimeout(draftTimer);
        window.location.reload();
        return true;
    };

    // ---- Copying all of it

    onClickOf('copy-all-button', async function () {
        const text = currentValue();
        try {
            await navigator.clipboard.writeText(text);
            notify(texts.copied, 'success');
        } catch {
            // (Only there on https, and where the browser allows it)
            selectAll();
            notify(texts.notCopied, 'warning');
        }
    });

    function selectAll(): void {
        if (useSimple || !monacoEditor) {
            simpleEditor.focus();
            simpleEditor.select(0, simpleEditor.getText().length);
            return;
        }
        const model = monacoEditor.getModel()!;
        const end = model.getPositionAt(model.getValueLength());
        monacoEditor.focus();
        monacoEditor.setSelection(new monaco.Range(1, 1, end.lineNumber, end.column));
    }

    // The contents of whichever view is shown
    function currentValue(): string {
        return useSimple || !monacoEditor ? simpleEditor.getText() : monacoEditor.getValue();
    }

    function updateDirty(): void {
        writeDraftSoon();
        document.dispatchEvent(new Event('editor-text-changed')); // (_ItemProblems.ts, editor-references.ts)
        if (dismissDraftOffer && draft && normalize(currentValue()) !== draft.text)
            endDraftOffer();
        // With auto-save, what isn't confirmed by the server yet is what would be lost
        if (liveSession) {
            isDirty = liveSession.hasPending();
            return;
        }
        isDirty = normalize(currentValue()) !== savedValue;
        if (canWrite)
            setButtonDisabled(saveButton, isDirty ? null : texts.nothingToSave);
    }

    function setSaving(saving: boolean): void {
        isSaving = saving;
        setButtonBusy(saveButton, saving);
    }

    // The editor's key shortcut (see shortcuts.ts) focuses it
    monacoElement.addEventListener('shortcut', function (e) {
        e.preventDefault();
        if (monacoEditor)
            monacoEditor.focus();
    });
    simpleElement.addEventListener('shortcut', function (e) {
        e.preventDefault();
        simpleEditor.focus();
    });
    simpleEditor.onChange(function (lengthBefore, changes) {
        liveSession?.localChange(TextOperation.fromEditorChanges(lengthBefore, changes));
        updateDirty();
    });

    // One zoom for both views (see editor.ts), so switching keeps the size
    editorZoom.bindZoomKeys(simpleElement);
    editorZoom.onChange(function (factor) {
        simpleElement.style.fontSize = factor + 'rem';
        simpleEditor.view.requestMeasure();
    });

    // ---- Saving ----

    // With nothing to save the Save button (and so its shortcut) does nothing, but the browser's own "save page" is never what is meant
    document.addEventListener('keydown', function (e) {
        if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 's') {
            e.preventDefault();
            // With auto-save, Save is hidden: Ctrl+S makes sure that the file is written as it is shown, and auto-save stays on
            if (liveSession)
                void saveNow(liveSession);
        }
    });

    window.saveFile = async function () {
        if (isSaving || liveSession || (!useSimple && !monacoEditor))
            return;

        setSaving(true);

        const value = currentValue();
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        let response: Response | undefined; // undefined: the server wasn't reached
        try {
            response = await fetch(window.location.pathname, {
                method: 'POST',
                // The version it was made on: refused (412) if someone saved the file meanwhile
                // (And the page, whose last change the list of open tabs shows)
                headers: {
                    'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8', 'X-Notes-Version': String(savedVersion),
                    ...live.pageHeaders()
                },
                body: value
            });
        } catch {
            response = undefined;
        } finally {
            setSaving(false);
        }
        if (response && response.status === 412) {
            // Stays until it is clicked away: the draft is kept, and the file as it is now can be looked at beside it
            // (The query as it is, ?edit staying ?edit rather than becoming ?edit=, with auto-save on, unless something turns it off)
            const query = window.location.search.replace(/^\?/, '').split('&').filter(part => part !== '' && !/^(autosave|draft)=/i.test(part));
            const staysOff = autoSaveDisabledReason !== null && !pageOptions.value('autoSave');
            const current = window.location.pathname + '?' + [...query, staysOff ? 'draft=false' : 'autosave=true'].join('&');
            notify(await response.text() || texts.changedMeanwhile, 'danger',
                { sticky: true, link: { text: texts.openCurrentState, href: current } });
            return;
        }
        if (!response || !response.ok) {
            const message = response ? await response.text() : '';
            notify(message || fillIn(texts.saveFailed, { status: response ? response.status : 'network error' }), 'danger');
            return;
        }
        savedValue = normalize(value);
        savedVersion = TextOperation.hash(savedValue);
        endDraftOffer();
        updateDirty();
    };
    onClickOf('save-button', () => window.saveFile());

    // ---- The two views ----

    async function showMonaco(): Promise<void> {
        simpleElement.hidden = true;
        monacoElement.hidden = false;
        fitEditorAboveKeyboard();

        if (!monacoLoading)
            monacoLoading = createEditor(monacoElement, {
                basePath: options.monacoPath,
                value: initialText,
                language: options.language,
                readOnly: !canWrite,
                readOnlyMessage: options.readOnlyMessage,
                suggestsWords: options.suggestsWords
            }).then(function (editor) {
                monacoEditor = editor;
                window.editor = editor;
                document.dispatchEvent(new Event('code-editor-ready')); // (_ItemProblems.ts)
                // The length of the text as of the last change Monaco told of. Monaco may tell of several changes at once, after all of them
                // were made, so the editor's length then is no longer the one before each change: every change it tells of moves this one
                let toldLength = editor.getModel()?.getValueLength() ?? 0;
                editor.onDidChangeModelContent(function (e) {
                    const isRemote = applyingRemote || remoteVersions.delete(e.versionId);
                    // (Each change is a range of the text before the event)
                    const lengthBefore = toldLength;
                    toldLength += e.changes.reduce((sum, change) => sum + change.text.length - change.rangeLength, 0);
                    if (liveSession && !isRemote && !useSimple)
                        liveSession.localChange(TextOperation.fromEditorChanges(lengthBefore, e.changes));
                    updateDirty();
                });
                if (liveSession)
                    whileApplyingRemote(() => editor.getModel()?.setEOL(LF));
                monacoCursors = remoteCursors.bindToMonaco(editor);
                editor.onDidChangeCursorSelection(() => {
                    if (!useSimple)
                        sendCursors();
                });
                editorCursorHistory.bind(editor);
                editorGoToLine.bind(editor, { goToLine: texts.goToLine, goToLineHint: texts.goToLineHint });
                monacoScroller = sourceScrollers.ofMonaco(editor, monacoElement);
                if (continuesLists) {
                    markdownLists.bindToMonaco(editor);
                    markdownBoxes.bind(editor);
                    referenceSuggestions.bind(editor);
                }
                editorFolding.bind(editor);
                if (options.language === 'markdown') {
                    markdownFolding.register();
                    void markdownHighlighting.register();
                    if (!options.isTranslation)
                        editorReferences.bindToMonaco(editor);
                }
                editorToolbar.bindToMonaco(editor);
                return editor;
            });

        const editor = await monacoLoading;
        if (useSimple)
            return; // the simple view was chosen again while Monaco loaded

        // What was typed in the simple view meanwhile (sent from there already, with auto-save)
        if (normalize(editor.getValue()) !== simpleEditor.getText())
            whileApplyingRemote(() => editor.setValue(simpleEditor.getText()));
        // (Once the text is the one that their places are in)
        for (const cursors of simpleCursors.takeAll())
            monacoCursors!.show(cursors);
        // Where the file was scrolled to when it was left, if the page opened with it (file-scroll-memory.ts). Once its text is in place, as
        // setting it scrolls to the top.
        // (A translation has other lines than the file)
        if (!tracksMonacoScroll && !options.isTranslation) {
            tracksMonacoScroll = true;
            fileScrollMemory.track(monacoScroller!, restoresMonacoScroll);
        }
        editor.focus();
        editorToolbar.update();
        window.editorReferences?.update();
        sendCursors();
    }

    function showSimple(): void {
        if (monacoEditor)
            simpleEditor.setText(monacoEditor.getValue());
        for (const cursors of monacoCursors?.takeAll() ?? [])
            simpleCursors.show(cursors);
        monacoElement.hidden = true;
        simpleElement.hidden = false;
        simpleEditor.view.requestMeasure();
        fitEditorAboveKeyboard();
        editorToolbar.update();
        window.editorReferences?.update();
    }

    // ---- Auto-save ----

    const autoSaveButton = document.getElementById('autosave-button');

    const autoSaveDisabledReason = pageOptions.disabledReason('autoSave');

    // Where the option can't be changed here, the button may still turn auto-save to what the option says (on, after a draft was restored)
    function updateAutoSaveButton(): void {
        if (autoSaveButton)
            setButtonDisabled(autoSaveButton, pageOptions.value('autoSave') === (liveSession !== null) ? autoSaveDisabledReason : null);
    }

    function whileApplyingRemote(apply: () => void): void {
        applyingRemote = true;
        try {
            apply();
        } finally {
            applyingRemote = false;
            const model = monacoEditor?.getModel();
            if (model)
                remoteVersions.add(model.getVersionId());
        }
    }

    // A change from the server, into the view that is shown (the other one takes the text when it is shown)
    const liveView: LiveEditingView = {
        getText: () => normalize(currentValue()),
        applyRemote(operation) {
            whileApplyingRemote(() => {
                if (!useSimple && monacoEditor)
                    applyToMonaco(monacoEditor, operation);
                else
                    simpleEditor.applyRemote(operation);
            });
            updateDirty();
        }
    };

    // As edits of ranges of the text before them, which Monaco applies all at once (and not onto the undo stack)
    function applyToMonaco(editor: MonacoCodeEditor, operation: TextOperation): void {
        const model = editor.getModel();
        if (!model)
            return;
        const edits: Array<{ start: number; end: number; text: string }> = [];
        let at = 0;
        for (const step of operation.steps) {
            if (typeof step === 'string')
                edits.push({ start: at, end: at, text: step });
            else if (step > 0)
                at += step;
            else {
                const last = edits[edits.length - 1];
                // What is inserted where something is deleted replaces it
                if (last && last.start === at && last.end === at)
                    last.end = at - step;
                else
                    edits.push({ start: at, end: at - step, text: '' });
                at -= step;
            }
        }
        model.applyEdits(edits.map(edit => {
            const start = model.getPositionAt(edit.start);
            const end = model.getPositionAt(edit.end);
            return { range: new monaco.Range(start.lineNumber, start.column, end.lineNumber, end.column), text: edit.text };
        }));
    }

    const autoSaveLabels: Record<LiveEditingState | 'off', string> = {
        connecting: texts.autoSaveConnecting,
        saved: texts.autoSaveOn,
        saving: texts.autoSaveSaving,
        offline: texts.autoSaveOffline,
        closed: texts.autoSaveOff,
        off: texts.autoSaveOff
    };

    // Green only while it is connected, yellow while it is connecting, red where it can't connect
    function showAutoSaveState(state: LiveEditingState | 'off'): void {
        if (!autoSaveButton)
            return;
        const on = state !== 'off' && state !== 'closed';
        autoSaveButton.classList.toggle('text-success', state === 'saved' || state === 'saving');
        autoSaveButton.classList.toggle('text-warning', state === 'connecting');
        autoSaveButton.classList.toggle('text-danger', state === 'offline');
        autoSaveButton.classList.toggle('text-body', !on);
        autoSaveButton.setAttribute('aria-pressed', String(on));
        autoSaveButton.dataset.label = autoSaveLabels[state];
        updateAutoSaveButton();
        updateDirty();
    }

    function startAutoSave(): void {
        if (liveSession || !canWrite || !live.available)
            return;
        const session = new LiveEditing(liveView, {
            onStateChange: showAutoSaveState,
            onClosed(text) {
                notify(text || texts.liveCantEdit, 'danger');
                endAutoSave(session);
            },
            onRejoined(text) {
                notify(text, 'warning');
            },
            onCursors(page, places) {
                const person = editorsOfFile.find(editor => editor.page === page);
                if (person)
                    shownCursors().show({ page, person, places });
                else
                    cursorsOfUnknown.set(page, places);
            }
        });
        liveSession = session;
        endDraftOffer(); // (the draft is sent now)
        // The server has line breaks as \n, as the simple view does
        if (monacoEditor)
            whileApplyingRemote(() => monacoEditor!.getModel()?.setEOL(LF));
        saveButton.hidden = true;
        session.start(savedValue);
        sendCursors();
    }

    // What the server confirmed counts as saved: Save takes over from there
    function endAutoSave(session: LiveEditing): void {
        if (liveSession !== session)
            return;
        savedValue = session.confirmedText();
        savedVersion = TextOperation.hash(savedValue);
        session.stop();
        liveSession = null;
        shownCursors().takeAll();
        cursorsOfUnknown.clear();
        saveButton.hidden = false;
        showAutoSaveState('off');
    }

    // ---- The others who edit the file live ----

    // Every page that edits the file live (this one too, if it does), as the server tells it (DocumentEditorsLiveUpdates.cs)
    interface DocumentEditor {
        page: string;
        userId: string;
        name: string;
    }

    let editorsOfFile: DocumentEditor[] = [];
    // The others' cursors, in the view that has the text as it is now (as currentValue): the other one takes them when it is shown
    const simpleCursors = simpleRemoteCursors.bind(simpleEditor);
    let monacoCursors: RemoteCursorsView | null = null; // once it is there
    // Those of pages that the page wasn't told about yet: where someone's cursor is may come just before who they are
    const cursorsOfUnknown = new Map<string, number[]>();
    const shownCursors = () => useSimple || !monacoCursors ? simpleCursors : monacoCursors;

    // A card with each of them, in their colors (a user with several pages once, with how many)
    const editorsCard = document.createElement('div');
    editorsCard.className = 'floating-card card shadow document-editors';
    editorsCard.hidden = true;
    const editorsList = document.createElement('div');
    editorsList.className = 'card-body d-flex align-items-center flex-wrap gap-2 py-2 px-3';
    editorsCard.appendChild(editorsList);
    document.getElementById('floating-cards')!.append(editorsCard); // last, so the messages that come in are above it

    const othersOf = (editors: DocumentEditor[]) => editors.filter(editor => editor.page !== live.pageId);

    function showEditorsCard(others: DocumentEditor[]): void {
        const byUser = new Map<string, { name: string; pages: number }>();
        for (const editor of others) {
            const user = byUser.get(editor.userId) ?? { name: editor.name, pages: 0 };
            user.pages++;
            byUser.set(editor.userId, user);
        }
        const icon = document.createElement('i');
        icon.className = 'fa-solid fa-users text-secondary';
        const label = document.createElement('span');
        label.className = 'text-secondary';
        label.textContent = texts.alsoEditing;
        const people = [...byUser].map(([userId, user]) => {
            const person = document.createElement('span');
            person.className = 'd-inline-flex align-items-center gap-1 text-nowrap';
            userColors.set(person, userId);
            const dot = document.createElement('span');
            dot.className = 'document-editor-dot';
            person.append(dot, user.pages > 1 ? `${user.name} (${user.pages})` : user.name);
            return person;
        });
        editorsList.replaceChildren(icon, label, ...people);
        editorsCard.hidden = byUser.size === 0;
    }

    live.on('documentEditors', data => {
        const hadOthers = othersOf(editorsOfFile).length > 0;
        editorsOfFile = data as DocumentEditor[];
        const others = othersOf(editorsOfFile);
        showEditorsCard(others);
        shownCursors().keepOnly(new Set(others.map(editor => editor.page)));
        for (const person of others) {
            const places = cursorsOfUnknown.get(person.page);
            if (places)
                shownCursors().show({ page: person.page, person, places });
            cursorsOfUnknown.delete(person.page);
        }
        // Without auto-save, what is typed here stays private, and a Save would undo what they change: said once, when they start
        if (canWrite && !liveSession && others.length > 0 && !hadOthers)
            notify(fillIn(texts.othersEditing, { names: [...new Set(others.map(editor => editor.name))].join(', ') }), 'info');
    });

    // Where this page's cursors are, for the others: anchor and head of each selection, in whichever view is shown
    function sendCursors(): void {
        if (!liveSession)
            return;
        if (useSimple) {
            const { start, end, isBackward } = simpleEditor.getSelection();
            liveSession.moveCursors(isBackward ? [end, start] : [start, end]);
            return;
        }
        const model = monacoEditor?.getModel();
        const selections = monacoEditor?.getSelections();
        if (!model || !selections)
            return;
        liveSession.moveCursors(selections.flatMap(selection => [
            model.getOffsetAt({ lineNumber: selection.selectionStartLineNumber, column: selection.selectionStartColumn }),
            model.getOffsetAt({ lineNumber: selection.positionLineNumber, column: selection.positionColumn })
        ]));
    }

    simpleEditor.onCursorMove(() => {
        if (useSimple)
            sendCursors();
    });

    async function saveNow(session: LiveEditing): Promise<void> {
        if (isSaving || !autoSaveButton)
            return;
        setSaving(true);
        setButtonBusy(autoSaveButton, true);
        try {
            await session.saveNow();
        } catch (e) {
            notify((e as Error).message || fillIn(texts.saveFailed, { status: 'network error' }), 'danger');
        } finally {
            setButtonBusy(autoSaveButton, false);
            setSaving(false);
        }
    }

    window.toggleAutoSave = function () {
        if (!autoSaveButton)
            return;
        const on = !liveSession;
        pageOptions.save({ autoSave: on });
        if (on)
            startAutoSave();
        else
            endAutoSave(liveSession!);
    };
    onClickOf('autosave-button', () => window.toggleAutoSave());

    // ---- Indenting in the simple view ----

    // Only shown in the simple view. Disabled in the code editor too, so that their shortcuts are left to Monaco, which has the same.
    const indentButtons = ['indent-button', 'outdent-button'].map(id => document.getElementById(id)).filter((button): button is HTMLElement => button !== null);
    for (const button of indentButtons)
        button.addEventListener('mousedown', e => e.preventDefault()); // the editor keeps the focus, and a phone its keyboard

    function updateIndentButtons(): void {
        for (const button of indentButtons) {
            button.hidden = !useSimple;
            setButtonDisabled(button, useSimple ? null : texts.codeEditorIndents);
        }
    }

    window.indentSimpleView = function (outdent) {
        if (!useSimple || !canWrite)
            return;
        const text = simpleEditor.getText(), selection = simpleEditor.getSelection();
        // (A list item goes a level deeper as a whole, as Tab does with it, markdown-lists.ts)
        const change = outdent ? textIndent.outdent : continuesLists && markdownLists.isInList(text, selection.start) ? textIndent.indentLines
            : textIndent.indent;
        simpleEditor.apply(change(text, selection));
    };
    onClickOf('indent-button', () => window.indentSimpleView(false));
    onClickOf('outdent-button', () => window.indentSimpleView(true));

    // ---- Folding, which only the code editor can ----

    const foldAllButton = document.getElementById('fold-all-button');
    onClickOf('fold-all-button', async function () {
        if (monacoEditor && !useSimple)
            await editorFolding.toggleAll(monacoEditor);
    });

    // The button leads to the other view, so its icon is that of the other view
    function updateViewButton(): void {
        updateIndentButtons();
        if (foldAllButton)
            foldAllButton.hidden = useSimple;
        const icon = viewButton.querySelector('.btn-icon')!;
        icon.classList.remove('fa-solid', 'fa-regular', 'fa-mobile-screen-button', 'fa-keyboard');
        icon.classList.add(...(useSimple ? ['fa-regular', 'fa-keyboard'] : ['fa-solid', 'fa-mobile-screen-button']));
        const label = useSimple ? texts.switchToCodeEditor : texts.switchToSimpleEditor;
        viewButton.dataset.label = label;
        viewButton.dataset.leadsTo = useSimple ? 'code' : 'simple';
        viewButton.setAttribute('aria-label', label);
        setButtonDisabled(viewButton, pageOptions.disabledReason('editor'));
    }

    window.toggleSimpleView = function () {
        if (pageOptions.disabledReason('editor') !== null)
            return;
        // The other view starts at the same part of the text
        const topLine = (useSimple ? simpleScroller : monacoScroller)?.readTopLine() ?? null;
        useSimple = !useSimple;
        pageOptions.save({ editor: useSimple ? 'simple' : 'code' });
        updateViewButton();
        if (useSimple) {
            showSimple();
            if (topLine !== null)
                simpleScroller.writeTopLine(topLine);
            sendCursors();
        } else
            void showMonaco().then(() => {
                if (topLine !== null && !useSimple)
                    monacoScroller?.writeTopLine(topLine);
            });
        updateDirty();
    };
    onClickOf('simple-view-button', () => window.toggleSimpleView());

    // ---- Room above a phone's keyboard ----

    // With a phone's keyboard open, only what is above it can be seen (the visual viewport), and typing at the bottom of an editor that goes
    // on under the keyboard scrolls the whole page, so the breadcrumb and the toolbar go out of sight. So the editor ends above the keyboard
    // (or the bottom of a low window) instead, and the page stays at its top while the editor has the focus.
    const NORMAL_HEIGHT = 0.75; // of the window, as the page's style has it
    const MIN_HEIGHT = 80;      // px, so that there is always some of it
    const BOTTOM_GAP = 8;       // px between the editor and the keyboard

    function fitEditorAboveKeyboard(): void {
        const viewport = window.visualViewport;
        const shown = useSimple ? simpleElement : monacoElement;
        if (!viewport || shown.hidden)
            return;

        // Where the editor starts with the page at its top, and how much room that leaves
        const top = shown.getBoundingClientRect().top + window.scrollY;
        const room = viewport.height - top - BOTTOM_GAP;
        const isCramped = room < window.innerHeight * NORMAL_HEIGHT;
        // (Not one that is out of sight anyway: the file was scrolled away from it, or opened where it was left)
        const cursor = useSimple ? null : monacoEditor?.getPosition();
        const wasCursorInView = useSimple ? simpleEditor.isCursorInView() : !!cursor && monacoEditor!.getVisibleRanges().some(range =>
            range.startLineNumber <= cursor.lineNumber && cursor.lineNumber <= range.endLineNumber);
        for (const element of [simpleElement, monacoElement])
            element.style.height = isCramped ? Math.max(MIN_HEIGHT, room) + 'px' : '';

        if (isCramped && shown.contains(document.activeElement)) {
            window.scrollTo(0, 0);
            // The cursor may now be under the new bottom of the editor
            if (wasCursorInView && useSimple)
                simpleEditor.revealCursor();
            else if (wasCursorInView && cursor) {
                monacoEditor!.layout();
                monacoEditor!.revealPositionInCenterIfOutsideViewport(cursor);
            }
        }
    }

    if (window.visualViewport)
        window.visualViewport.addEventListener('resize', fitEditorAboveKeyboard);
    window.addEventListener('resize', fitEditorAboveKeyboard);
    // Opening the keyboard may come before or after the focus does
    simpleElement.addEventListener('focusin', fitEditorAboveKeyboard);
    monacoElement.addEventListener('focusin', fitEditorAboveKeyboard);

    // ---- The other components of the page ----

    window.beforeRename = () => {
        updateDirty();
        if (isDirty || isSaving) {
            notify(texts.unsavedBeforeRenaming, 'warning');
            return false;
        }
        return undefined;
    };

    // What isn't saved is kept as a draft, so leaving asks nothing; only where the browser can't keep it (full, blocked) does its own prompt
    // ask before it is lost
    window.addEventListener('beforeunload', function (e) {
        writeDraft();
        if (isDirty && !discarding && (draftUnstorable || !usesDraft))
            e.preventDefault();
    });

    // ---- Start ----

    // Last, as it needs everything above. Monaco is made once it has loaded.
    const startPosition = editorStartPosition.read();
    // The view it opens with goes back to where the file was scrolled to when it was left (file-scroll-memory.ts, also in the preview),
    // unless the address leads to a place: the simple view once it is shown (it can't be measured before), Monaco once it is made. The other
    // one starts at the same part of the text when it is shown (toggleSimpleView).
    restoresMonacoScroll = !useSimple && !startPosition;
    if (options.language === 'markdown' && !options.isTranslation) {
        editorReferences.start({ text: options.contents, references: options.references, asksServer: canWrite });
        editorReferences.bindToSimple(simpleEditor);
    }
    updateViewButton();
    // (Not with a restored draft, which stays private until auto-save is turned on by hand)
    updateAutoSaveButton();
    if (autoSaveButton && pageOptions.value('autoSave') && !draft)
        startAutoSave();
    // (A restored draft is something to save)
    updateDirty();
    if (useSimple) {
        showSimple();
        if (startPosition)
            editorStartPosition.goToInSimple(simpleEditor, startPosition);
    }
    if (!options.isTranslation)
        fileScrollMemory.track(simpleScroller, useSimple && !startPosition);
    if (options.isTranslation && window.unsavedAnswer)
        void showUnsavedTranslation(window.unsavedAnswer);
    if (!useSimple) {
        void showMonaco().then(function () {
            if (startPosition && !useSimple)
                editorStartPosition.goToInMonaco(monacoEditor!, startPosition);
        });
    }
})();
