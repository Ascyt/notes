// The preferences of an entry (PreferencesView.cshtml, which says what it does). What the page knows comes from #preferences-options: the
// user's own block for the path, the schemas, the paths the options are looked for at, and every option as the server decided it. The
// browser's own preferences (local) are kept here, in localStorage, and never sent: this script checks them, and puts them into what applies.
(function () {
    interface AppliedSetting {
        name: string;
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
        default: unknown;
        type: string;
        choices: string[];
        min: number;
        max: number;
        step: number;
    }

    interface AppliedRedirect {
        keyword: string;
        to: string;
        listed: boolean;
        source: string;
    }

    interface AppliedOptions {
        settings: AppliedSetting[];
        /** Null for a file, which has no keywords. */
        redirects: AppliedRedirect[] | null;
        redirectsDescription: string;
        redirectsValues: string;
        redirectsImplemented: boolean;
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

    /** One path of the browser's own preferences, in the form of the entries of a user's preferences.json. */
    interface LocalEntry {
        path: string;
        inherit?: boolean;
        options: Block;
    }

    /** A block of options as the editor shows it: inherit, then the options. */
    type Block = Record<string, unknown>;

    /** A value of the right editor that is colored, and what hovering it says. */
    interface Mark {
        line: number;
        startColumn: number;
        endColumn: number;
        source: string;
        hover: string;
    }

    const LOCAL_KEY = 'notes.preferences';
    const OWN_URI = 'inmemory://app/preferences.json';
    const options: PreferencesPageOptions = JSON.parse(document.getElementById('preferences-options')!.textContent!);
    const texts = textsOf('preferences-texts');
    const errorBox = document.getElementById('preferences-errors')!;
    const saveButton = document.getElementById('save-button')!;
    // Layers below the browser's own, which it may decide over
    const BELOW_LOCAL = ['user', 'options', 'default'];
    // What the browser can tell by itself (docs/preferences/editing.md): the system's theme, and a phone (a touch screen narrower than 768 pixels)
    const systemDark = window.matchMedia('(prefers-color-scheme: dark)');
    const phone = window.matchMedia('(pointer: coarse) and (max-width: 767.98px)');

    let applies = options.applies;
    let layer: 'user' | 'local' = options.isLoggedIn ? 'user' : 'local';
    let ownEditor: MonacoCodeEditor | null = null;
    let appliesEditor: MonacoCodeEditor | null = null;
    let appliesDecorations: string[] = [];
    let savedVersionId: number | null = null;
    let isDirty = false;
    let isSaving = false;

    // ---- The browser's own preferences

    // localStorage can throw (blocked storage, private mode), and what isn't in the expected form counts as nothing
    function readLocal(): LocalEntry[] {
        try {
            const parsed = JSON.parse(localStorage.getItem(LOCAL_KEY) ?? '{}');
            const entries: unknown = parsed?.entries;
            return Array.isArray(entries)
                ? entries.filter((entry): entry is LocalEntry => isObject(entry) && typeof entry.path === 'string' && isObject(entry.options))
                : [];
        } catch {
            return [];
        }
    }

    function writeLocal(entries: LocalEntry[]): void {
        if (entries.length === 0)
            localStorage.removeItem(LOCAL_KEY);
        else
            localStorage.setItem(LOCAL_KEY, JSON.stringify({ entries }));
    }

    // Paths are compared ignoring case, as names are
    function isSamePath(path: string, other: string): boolean {
        return path.toLowerCase() === other.toLowerCase();
    }

    function localBlockOf(path: string): Block | null {
        const entry = readLocal().find(e => isSamePath(e.path, path));
        if (!entry)
            return null;
        const block: Block = {};
        if (typeof entry.inherit === 'boolean')
            block.inherit = entry.inherit;
        return Object.assign(block, entry.options);
    }

    function isObject(value: unknown): value is Record<string, unknown> {
        return typeof value === 'object' && value !== null && !Array.isArray(value);
    }

    function blockText(block: Block): string {
        return Object.keys(block).length === 0 ? '{}' : JSON.stringify(block, null, 4);
    }

    // ---- Checking the browser's own preferences, with the rules the server has for them (OptionsParser, place Local)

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

    function takesValue(setting: AppliedSetting, value: unknown): boolean {
        if (value === null)
            return true;
        switch (setting.type) {
            case 'boolean':
                return typeof value === 'boolean';
            case 'choice':
                return typeof value === 'string' && setting.choices.includes(value);
            case 'number':
                return typeof value === 'number' && Number.isInteger(value) && value >= setting.min && value <= setting.max
                    && (value - setting.min) % setting.step === 0;
            default:
                return typeof value === 'string' && value.length > 0;
        }
    }

    function propertiesOf(option: string): AppliedSetting[] {
        return applies.settings.filter(setting => setting.name.startsWith(option + '.'));
    }

    /** The block, or what is wrong with it. */
    function checkLocal(text: string): { block: Block | null; errors: string[] } {
        let parsed: unknown;
        try {
            parsed = JSON.parse(withoutComments(text));
        } catch (e) {
            return { block: null, errors: [fillIn(texts.localNotJson, { error: (e as Error).message })] };
        }
        if (!isObject(parsed))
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
                else if (!takesValue(setting, value))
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
            if (!isObject(value)) {
                notAValue(key, '{ ... } | null');
                continue;
            }
            for (const [name, propertyValue] of Object.entries(value)) {
                const property = properties.find(p => p.name === key + '.' + name);
                if (!property)
                    notHere(key + '.' + name);
                else if (!takesValue(property, propertyValue))
                    notAValue(key + '.' + name, property.values);
            }
        }
        return errors.length > 0 ? { block: null, errors } : { block: parsed, errors };
    }

    // ---- What applies: what the server decided, with the browser's own preferences where they come first

    /** What the block sets the setting to (null: automatic), or undefined if it doesn't set it. */
    function setIn(block: Block, setting: AppliedSetting): { value: unknown } | undefined {
        const dot = setting.name.indexOf('.');
        if (dot < 0)
            return setting.name in block ? { value: block[setting.name] } : undefined;
        const object = block[setting.name.slice(0, dot)];
        const property = setting.name.slice(dot + 1);
        if (object === null)
            return { value: null };
        return isObject(object) && property in object ? { value: object[property] } : undefined;
    }

    /** The browser's own value, walked as the server walks a user's preferences (the first block that sets it; inherit: false ends it). */
    function localValueOf(setting: AppliedSetting): { value: unknown } | undefined {
        const paths = setting.entryOnly ? options.paths.slice(0, 1) : options.paths;
        for (const path of paths) {
            const block = localBlockOf(path);
            if (!block)
                continue;
            const set = setIn(block, setting);
            if (set)
                return set;
            if (block.inherit === false)
                return undefined;
        }
        return undefined;
    }

    /** What the app can tell the setting is where it is left to it, or undefined if nothing can be told. */
    function inferredOf(setting: AppliedSetting): unknown {
        switch (setting.name) {
            case 'theme': return systemDark.matches ? 'dark' : 'light';
            case 'editor': return phone.matches ? 'simple' : 'code';
            default: return setting.inferred ?? undefined;
        }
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
        if (setting.locally && BELOW_LOCAL.includes(setting.source)) {
            const local = localValueOf(setting);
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
            return implemented ? description : texts.notImplementedYet + ' ' + description;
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
                    const json = redirect.listed ? JSON.stringify({ to: redirect.to, listed: true }).replace(/,/g, ', ') : JSON.stringify(redirect.to);
                    const start = '        ' + JSON.stringify(redirect.keyword) + ': ';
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
        appliesEditor.setValue(text);
        appliesDecorations = appliesEditor.deltaDecorations(appliesDecorations, marks.map(mark => ({
            range: new monaco.Range(mark.line, mark.startColumn, mark.line, mark.endColumn),
            options: { inlineClassName: 'preference-from-' + mark.source, hoverMessage: { value: mark.hover } }
        })));
    }

    // ---- The left editor: the user's own block, or the browser's

    function ownText(): string {
        return layer === 'user' ? options.ownContents : blockText(localBlockOf(options.entryPath) ?? {});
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

    // The user's own can't be changed while their file isn't valid (the account page fixes it)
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
        if (ownEditor!.getValue().replace(/\r\n/g, '\n') !== saved.text)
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
        const entries = readLocal().filter(entry => !isSamePath(entry.path, options.entryPath));
        if (Object.keys(block).length > 0) {
            const { inherit, ...rest } = block;
            const entry: LocalEntry = { path: options.entryPath, options: rest };
            if (typeof inherit === 'boolean')
                entry.inherit = inherit;
            entries.push(entry);
        }
        try {
            writeLocal(entries);
        } catch {
            notify(fillIn(texts.saveFailed, { status: 'localStorage' }), 'danger');
            return;
        }
        markSaved();
        showApplies();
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

    // The browser's own preferences changed in another tab: what applies follows. So does what is inferred from the system.
    window.addEventListener('storage', function (e) {
        if (e.key === LOCAL_KEY || e.key === null)
            showApplies();
    });
    systemDark.addEventListener('change', showApplies);
    phone.addEventListener('change', showApplies);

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
