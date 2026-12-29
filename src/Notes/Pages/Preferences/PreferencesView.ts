// The preferences of an entry (PreferencesView.cshtml, which says what it does). What the page knows comes from #preferences-options: the
// user's own block for the path, the schemas, the paths the options are looked for at, and every option as the server decided it. The
// browser's own preferences (local-preferences.ts) are never sent: this script checks what is typed, and puts them into what applies.
(function () {
    interface AppliedSetting extends CheckedSetting {
        description: string;
        parentDescription: string | null;
        values: string;
        value: unknown;
        /** Where it is automatic, what the server can tell it is (the Markdown title); otherwise null. */
        inferred: unknown;
        source: string;
        automatic: boolean;
        configDirectory: string | null;
        locally: boolean;
        entryOnly: boolean;
        /** Whether anything applies it yet. */
        implemented: boolean;
    }

    interface AppliedRedirect {
        shortName: string;
        to: string;
        title: string | null;
        listed: boolean;
        pinned: boolean;
        source: string;
    }

    interface AppliedOptions {
        settings: AppliedSetting[];
        /** Null for a file, which has no short names. */
        redirects: AppliedRedirect[] | null;
        redirectsDescription: string;
        redirectsValues: string;
        redirectsImplemented: boolean;
        notImplementedYet: string;
    }

    interface PreferencesPageOptions {
        monacoPath: string;
        isLoggedIn: boolean;
        canSaveOwn: boolean;
        ownContents: string;
        userSchema: object;
        localSchema: object;
        entryPath: string;
        paths: string[];
        applies: AppliedOptions;
    }

    /** A value of the right editor that is colored, and what hovering it says. */
    interface Mark {
        line: number;
        startColumn: number;
        endColumn: number;
        source: string;
        hover: string;
    }

    const OWN_URI = 'inmemory://app/preferences.json';
    const options: PreferencesPageOptions = JSON.parse(document.getElementById('preferences-options')!.textContent!);
    const texts = textsOf('preferences-texts');
    const errorBox = document.getElementById('preferences-errors')!;
    const saveButton = document.getElementById('save-button')!;
    // Layers below the local preferences, which these may decide over
    const BELOW_LOCAL = ['user', 'options', 'default'];

    let applies = options.applies;
    let layer: 'user' | 'local' = options.isLoggedIn ? 'user' : 'local';
    let ownEditor: MonacoCodeEditor | null = null;
    let appliesEditor: MonacoCodeEditor | null = null;
    let appliesDecorations: string[] = [];
    let savedVersionId: number | null = null;
    let isDirty = false;
    let isSaving = false;

    function blockText(block: OptionsBlock): string {
        return Object.keys(block).length === 0 ? '{}' : JSON.stringify(block, null, 4);
    }

    // ---- Checking the local preferences, with the rules the server has for them (OptionsParser, place Local)

    // JSON with comments: the comments are taken out, strings left as they are
    function withoutComments(text: string): string {
        let result = '';
        let i = 0;
        while (i < text.length) {
            const c = text[i];
            if (c === '"') {
                let end = i + 1;
                while (end < text.length && text[end] !== '"')
                    end += text[end] === '\\' ? 2 : 1;
                result += text.slice(i, end + 1);
                i = end + 1;
            } else if (c === '/' && text[i + 1] === '/') {
                while (i < text.length && text[i] !== '\n')
                    i++;
            } else if (c === '/' && text[i + 1] === '*') {
                const end = text.indexOf('*/', i + 2);
                i = end < 0 ? text.length : end + 2;
            } else {
                result += c;
                i++;
            }
        }
        return result;
    }

    function propertiesOf(option: string): AppliedSetting[] {
        return applies.settings.filter(setting => setting.name.startsWith(option + '.'));
    }

    /** The block, or what is wrong with it. */
    function checkLocal(text: string): { block: OptionsBlock | null; errors: string[] } {
        let parsed: unknown;
        try {
            parsed = JSON.parse(withoutComments(text));
        } catch (e) {
            return { block: null, errors: [fillIn(texts.localNotJson, { error: (e as Error).message })] };
        }
        if (!isJsonObject(parsed))
            return { block: null, errors: [texts.localNotAnObject] };

        const errors: string[] = [];
        const notHere = (where: string) => errors.push(fillIn(texts.localNotHere, { where }));
        const notAValue = (where: string, values: string) => errors.push(fillIn(texts.localNotAValue, { where, values }));
        for (const [key, value] of Object.entries(parsed)) {
            if (key === 'inherit') {
                if (typeof value !== 'boolean')
                    notAValue(key, 'true | false');
                continue;
            }

            const setting = applies.settings.find(s => s.name === key);
            if (setting) {
                if (!setting.locally)
                    notHere(key);
                else if (!localPreferences.takesValue(setting, value))
                    notAValue(key, setting.values);
                continue;
            }

            // An option that is an object: each of its properties, or null for all of them
            const properties = propertiesOf(key);
            if (properties.length === 0 || properties.some(property => !property.locally)) {
                notHere(key);
                continue;
            }
            if (value === null)
                continue;
            if (!isJsonObject(value)) {
                notAValue(key, '{ ... } | null');
                continue;
            }
            for (const [name, propertyValue] of Object.entries(value)) {
                const property = properties.find(p => p.name === key + '.' + name);
                if (!property)
                    notHere(key + '.' + name);
                else if (!localPreferences.takesValue(property, propertyValue))
                    notAValue(key + '.' + name, property.values);
            }
        }
        return errors.length > 0 ? { block: null, errors } : { block: parsed, errors };
    }

    // ---- What applies: what the server decided, with the local preferences where they come first

    /** What the app can tell the setting is where it is left to it, or undefined if nothing can be told. */
    function inferredOf(setting: AppliedSetting): unknown {
        return pageOptions.inferred(setting.name) ?? setting.inferred ?? undefined;
    }

    interface Shown {
        value: unknown;
        source: string;
        automatic: boolean;
        configDirectory: string | null;
        /** For an inferred value, the layer that set it to automatic (not the default, where nothing set it). */
        automaticBy: string | null;
    }

    function shownOf(setting: AppliedSetting): Shown {
        let shown: Shown = {
            value: setting.value, source: setting.source, automatic: setting.automatic, configDirectory: setting.configDirectory, automaticBy: null
        };
        if (setting.locally && pageOptions.localCounts(setting.name) && BELOW_LOCAL.includes(setting.source)) {
            const local = localPreferences.valueOf(setting, setting.entryOnly ? options.paths.slice(0, 1) : options.paths);
            if (local)
                shown = local.value === null
                    ? { value: setting.default, source: 'local', automatic: true, configDirectory: null, automaticBy: null }
                    : { value: local.value, source: 'local', automatic: false, configDirectory: null, automaticBy: null };
        }

        // Left to the app: what it can tell takes the place of the default
        const inferred = shown.automatic ? inferredOf(setting) : undefined;
        if (inferred === undefined)
            return shown;
        return {
            value: inferred, source: 'inferred', automatic: true, configDirectory: shown.configDirectory,
            automaticBy: shown.source === 'default' ? null : shown.source
        };
    }

    function sourceLabel(source: string): string {
        switch (source) {
            case 'forced': return texts.sourceForced;
            case 'address': return texts.sourceAddress;
            case 'local': return texts.sourceLocal;
            case 'user': return texts.sourceUser;
            case 'options': return texts.sourceOptions;
            case 'inferred': return texts.sourceInferred;
            default: return texts.sourceDefault;
        }
    }

    // For admins, the configuration that sets it links to its editor (Markdown of the hover)
    function hoverOf(source: string, automatic: boolean, configDirectory: string | null, automaticBy: string | null = null): string {
        let hover = sourceLabel(source);
        if (automaticBy !== null)
            hover += ' ' + fillIn(texts.setToAutomaticBy, { source: sourceLabel(automaticBy) });
        else if (automatic && source !== 'inferred')
            hover += ' ' + texts.automatic;
        if (configDirectory !== null) {
            const link = '[' + configDirectory.replace(/[\\[\]()*_`]/g, '\\$&') + '](' + window.location.origin + encodeURI(configDirectory) + '?config)';
            hover += ' ' + fillIn(texts.inConfigurationOf, { path: link });
        }
        return hover;
    }

    /** A redirect as a configuration writes it: the target alone where nothing else is set. */
    function redirectText(redirect: AppliedRedirect): string {
        if (redirect.title === null && !redirect.listed && !redirect.pinned)
            return JSON.stringify(redirect.to);

        const properties = ['"to": ' + JSON.stringify(redirect.to)];
        if (redirect.title !== null)
            properties.push('"title": ' + JSON.stringify(redirect.title));
        if (redirect.listed)
            properties.push('"listed": true');
        if (redirect.pinned)
            properties.push('"pinned": true');
        return '{ ' + properties.join(', ') + ' }';
    }

    /** The text of the right editor, and where its values are. Each option has what it does above it, and the values it takes next to it. */
    function appliesText(): { text: string; marks: Mark[] } {
        const lines: string[] = ['// ' + texts.appliesComment, '{'];
        const marks: Mark[] = [];

        // Options that are objects are written as one, with their properties inside
        type Item = { setting: AppliedSetting } | { parent: string; description: string; properties: AppliedSetting[] };
        const items: Item[] = [];
        for (const setting of applies.settings) {
            const dot = setting.name.indexOf('.');
            if (dot < 0) {
                items.push({ setting });
                continue;
            }
            const parent = setting.name.slice(0, dot);
            const last = items[items.length - 1];
            if (last && 'parent' in last && last.parent === parent)
                last.properties.push(setting);
            else
                items.push({ parent, description: setting.parentDescription ?? '', properties: [setting] });
        }

        function addValue(indent: string, name: string, setting: AppliedSetting, comma: boolean): void {
            const shown = shownOf(setting);
            const json = JSON.stringify(shown.value ?? null);
            const start = indent + JSON.stringify(name) + ': ';
            lines.push(start + json + (comma ? ',' : '') + '   // ' + setting.values);
            marks.push({
                line: lines.length, startColumn: start.length + 1, endColumn: start.length + 1 + json.length, source: shown.source,
                hover: hoverOf(shown.source, shown.automatic, shown.configDirectory, shown.automaticBy)
            });
        }

        // The comment above an option, which says first where nothing applies it yet
        function describe(description: string, implemented: boolean): string {
            return implemented ? description : applies.notImplementedYet + ' ' + description;
        }

        const hasRedirects = applies.redirects !== null;
        items.forEach(function (item, index) {
            const comma = index < items.length - 1 || hasRedirects;
            if ('setting' in item) {
                lines.push('    // ' + describe(item.setting.description, item.setting.implemented));
                addValue('    ', item.setting.name, item.setting, comma);
                return;
            }
            lines.push('    // ' + describe(item.description, item.properties.some(property => property.implemented)));
            lines.push('    ' + JSON.stringify(item.parent) + ': {');
            item.properties.forEach(function (property, propertyIndex) {
                // (Where none of them is, the object's comment says so already)
                lines.push('        // ' + describe(property.description, property.implemented || item.properties.every(p => !p.implemented)));
                addValue('        ', property.name.slice(item.parent.length + 1), property, propertyIndex < item.properties.length - 1);
            });
            lines.push('    }' + (comma ? ',' : ''));
        });

        if (applies.redirects !== null) {
            lines.push('    // ' + describe(applies.redirectsDescription, applies.redirectsImplemented));
            if (applies.redirects.length === 0)
                lines.push('    "redirects": {}   // ' + applies.redirectsValues);
            else {
                lines.push('    "redirects": {   // ' + applies.redirectsValues);
                applies.redirects.forEach(function (redirect, index) {
                    const json = redirectText(redirect);
                    const start = '        ' + JSON.stringify(redirect.shortName) + ': ';
                    lines.push(start + json + (index < applies.redirects!.length - 1 ? ',' : ''));
                    marks.push({
                        line: lines.length, startColumn: start.length + 1, endColumn: start.length + 1 + json.length, source: redirect.source,
                        hover: hoverOf(redirect.source, false, null)
                    });
                });
                lines.push('    }');
            }
        }

        lines.push('}');
        return { text: lines.join('\n'), marks };
    }

    function showApplies(): void {
        if (!appliesEditor)
            return;
        const { text, marks } = appliesText();
        const scrollTop = appliesEditor.getScrollTop();
        appliesEditor.setValue(text);
        appliesEditor.setScrollTop(scrollTop); // (Setting the text goes to the top)
        appliesDecorations = appliesEditor.deltaDecorations(appliesDecorations, marks.map(mark => ({
            range: new monaco.Range(mark.line, mark.startColumn, mark.line, mark.endColumn),
            options: { inlineClassName: 'preference-from-' + mark.source, hoverMessage: { value: mark.hover } }
        })));
    }

    // ---- The left editor: the user's own block, or the browser's

    const normalizedText = (editor: MonacoCodeEditor) => editor.getValue().replace(/\r\n/g, '\n');

    function ownText(): string {
        return layer === 'user' ? options.ownContents : blockText(localPreferences.blockOf(options.entryPath) ?? {});
    }

    // The schema of the layer completes and checks what is typed (the browser may only set some options)
    function useSchema(api: MonacoApi): void {
        api.languages.json.jsonDefaults.setDiagnosticsOptions({
            validate: true,
            allowComments: true,
            comments: 'ignore',
            trailingCommas: 'error',
            schemas: [{
                uri: 'inmemory://app/preferences-schema.json', fileMatch: [OWN_URI],
                schema: layer === 'user' ? options.userSchema : options.localSchema
            }]
        });
    }

    function markSaved(): void {
        savedVersionId = ownEditor!.getModel()!.getAlternativeVersionId();
        updateDirty();
    }

    function updateDirty(): void {
        isDirty = ownEditor!.getModel()!.getAlternativeVersionId() !== savedVersionId;
        setButtonDisabled(saveButton, isDirty ? null : texts.nothingToSave);
    }

    // The user's own can't be changed while their file isn't valid (the editor of all preferences fixes it)
    function loadLayer(): void {
        const editor = ownEditor!;
        useSchema(monaco);
        editor.setValue(ownText());
        editor.updateOptions({ readOnly: layer === 'user' && !options.canSaveOwn });
        errorBox.classList.add('d-none');
        markSaved();
    }

    // Replaces everything in the editor, in a way that can be undone
    function replaceAll(text: string): void {
        const editor = ownEditor!;
        const model = editor.getModel()!;
        editor.pushUndoStop();
        editor.executeEdits('preferences', [{ range: model.getFullModelRange(), text: text }]);
        editor.pushUndoStop();
    }

    function showErrors(message: string): void {
        errorBox.textContent = message;
        errorBox.classList.remove('d-none');
    }

    async function saveOwn(text: string): Promise<void> {
        const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
        let response: Response | undefined; // undefined: the server wasn't reached
        try {
            response = await fetch(window.location.pathname + '?preferences', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8' },
                body: text
            });
        } catch {
            response = undefined;
        }

        const status = response ? response.status : 'network error';
        if (!response || !response.ok) {
            const message = response ? await response.text() : '';
            showErrors(message || fillIn(texts.saveFailed, { status }));
            notify(status === 400 ? texts.notValid : (message.split('\n')[0] || fillIn(texts.saveFailed, { status })), 'danger');
            return;
        }

        // The server answers with the block as it saved it (without comments) and with what applies now
        const saved: { text: string; applies: AppliedOptions } = await response.json();
        options.ownContents = saved.text;
        applies = saved.applies;
        if (normalizedText(ownEditor!) !== saved.text)
            replaceAll(saved.text);
        markSaved();
        showApplies();
        notify(texts.saved, 'success');
    }

    function saveLocal(text: string): void {
        const { block, errors } = checkLocal(text);
        if (!block) {
            showErrors(errors.join('\n'));
            notify(texts.notValid, 'danger');
            return;
        }

        // inherit is kept next to the options, as in a user's preferences; {} takes the path out
        const entries = localPreferences.read().filter(entry => !localPreferences.isSamePath(entry.path, options.entryPath));
        if (Object.keys(block).length > 0) {
            const { inherit, ...rest } = block;
            const entry: LocalEntry = { path: options.entryPath, options: rest };
            if (typeof inherit === 'boolean')
                entry.inherit = inherit;
            entries.push(entry);
        }
        try {
            localPreferences.write(entries); // (What applies follows, see localpreferenceschange)
        } catch {
            notify(fillIn(texts.saveFailed, { status: 'localStorage' }), 'danger');
            return;
        }
        markSaved();
        notify(texts.savedLocally, 'success');
    }

    async function save(): Promise<void> {
        if (!ownEditor || isSaving || !isDirty)
            return;

        isSaving = true;
        setButtonBusy(saveButton, true);
        errorBox.classList.add('d-none');
        try {
            if (layer === 'user')
                await saveOwn(ownEditor.getValue());
            else
                saveLocal(ownEditor.getValue());
        } finally {
            isSaving = false;
            setButtonBusy(saveButton, false);
        }
    }

    function reset(): void {
        if (!ownEditor)
            return;
        replaceAll('{}');
        ownEditor.focus();
    }

    /** What can be set in the layer, opened if that of the other one was. */
    function showDocumentationOfLayer(): void {
        const lists = [...document.querySelectorAll<HTMLDetailsElement>('[data-documented-properties]')];
        const isOpen = lists.some(list => !list.hidden && list.open);
        for (const list of lists) {
            list.hidden = list.dataset.documentedProperties !== layer;
            list.open = isOpen;
        }
    }

    // The switch between the user's own and the browser's (only for those logged in); changes that aren't saved are lost, after asking
    document.querySelectorAll<HTMLInputElement>('input[name="preferences-layer"]').forEach(function (input) {
        input.addEventListener('change', function () {
            if (!ownEditor || !input.checked)
                return;
            if (isDirty && !window.confirm(texts.discardChanges)) {
                document.querySelector<HTMLInputElement>('#layer-' + layer)!.checked = true;
                return;
            }
            layer = input.value === 'local' ? 'local' : 'user';
            loadLayer();
            showDocumentationOfLayer();
            ownEditor.focus();
        });
    });

    // The editors' key shortcuts (see shortcuts.ts) focus them
    document.getElementById('editor')!.addEventListener('shortcut', function (e) {
        e.preventDefault();
        ownEditor?.focus();
    });
    document.getElementById('applies-editor')!.addEventListener('shortcut', function (e) {
        e.preventDefault();
        appliesEditor?.focus();
    });

    // With nothing to save the Save button (and so its shortcut) does nothing, but the browser's own "save page" is never what is meant
    document.addEventListener('keydown', function (e) {
        if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 's')
            e.preventDefault();
    });

    onClickOf('save-button', save);
    onClickOf('reset-button', reset);

    // The local preferences changed, here (also by the theme button or the zoom) or in another tab: what applies follows, and so does
    // the left editor where it shows them, unless something is typed in it
    function onLocalChange(): void {
        showApplies();
        if (ownEditor && layer === 'local' && !isDirty && normalizedText(ownEditor) !== ownText())
            loadLayer();
    }
    window.addEventListener('localpreferenceschange', onLocalChange);
    window.addEventListener('storage', function (e) {
        if (e.key === localPreferences.STORAGE_KEY || e.key === null)
            onLocalChange();
    });
    // What is inferred follows the system
    pageOptions.onInferredChange('theme', showApplies);
    pageOptions.onInferredChange('editor', showApplies);

    // Built-in browser prompt when leaving with unsaved changes
    window.addEventListener('beforeunload', function (e) {
        if (isDirty)
            e.preventDefault();
    });

    // Last, as it needs everything above. The editors themselves are made once Monaco has loaded.
    void (async function () {
        ownEditor = await createEditor(document.getElementById('editor')!, {
            basePath: options.monacoPath,
            value: ownText(),
            language: 'json',
            uri: OWN_URI,
            onBeforeCreate: useSchema
        });
        window.editor = ownEditor;
        ownEditor.updateOptions({ readOnly: layer === 'user' && !options.canSaveOwn });
        markSaved();
        ownEditor.onDidChangeModelContent(updateDirty);

        appliesEditor = await createEditor(document.getElementById('applies-editor')!, {
            basePath: options.monacoPath,
            value: '',
            language: 'json',
            uri: 'inmemory://app/applies.json',
            readOnly: true
        });
        showApplies();
        ownEditor.focus();
    })();
})();
