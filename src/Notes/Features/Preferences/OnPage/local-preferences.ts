// The browser's own preferences (docs/preferences/layers.md, Local preferences): kept in localStorage in the form of the entries of a user's
// preferences.json, and never sent. This script only keeps, checks and looks them up; what applies on the page is decided in page-options.ts.
//
//   localPreferences.read(), write(entries)     all of them ({ path, inherit, options } for each path)
//   localPreferences.blockOf(path)              what is set for one path, or null
//   localPreferences.valueOf(setting, paths)    { value } of the first path that sets it (null: automatic), or undefined
//   localPreferences.saveForAll(values)         sets options for "/", by their dotted names
//   localPreferences.clear()                    forgets all of them
//
// A `localpreferenceschange` event is fired on window whenever this page changed them.
// This script is loaded in the head, before the theme is set.
(function () {
    const STORAGE_KEY = 'notes.preferences';

    // ---- Keeping them

    // localStorage can throw (blocked storage, private mode), and what isn't in the expected form counts as nothing
    function read(): LocalEntry[] {
        try {
            const entries: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '{}')?.entries;
            return Array.isArray(entries)
                ? entries.filter((entry): entry is LocalEntry => isJsonObject(entry) && typeof entry.path === 'string' && isJsonObject(entry.options))
                : [];
        } catch {
            return [];
        }
    }

    function write(entries: LocalEntry[]): void {
        if (entries.length === 0)
            localStorage.removeItem(STORAGE_KEY);
        else
            localStorage.setItem(STORAGE_KEY, JSON.stringify({ entries }));
        window.dispatchEvent(new CustomEvent('localpreferenceschange'));
    }

    // Paths are compared ignoring case, as names are
    function isSamePath(path: string, other: string): boolean {
        return path.toLowerCase() === other.toLowerCase();
    }

    function blockOf(path: string): OptionsBlock | null {
        const entry = read().find(entry => isSamePath(entry.path, path));
        if (!entry)
            return null;
        return typeof entry.inherit === 'boolean' ? { inherit: entry.inherit, ...entry.options } : { ...entry.options };
    }

    // ---- Looking them up

    function takesValue(setting: CheckedSetting, value: unknown): boolean {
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

    /** What the block sets the setting to (null: automatic), or undefined if it doesn't set it (or to a value it doesn't take). */
    function setIn(block: OptionsBlock, setting: CheckedSetting): { value: unknown } | undefined {
        const [option, property] = setting.name.split('.');
        let value = block[option];
        // (An object set to null sets all of its properties to it)
        if (property !== undefined && value !== null)
            value = isJsonObject(value) ? value[property] : undefined;
        return value !== undefined && takesValue(setting, value) ? { value } : undefined;
    }

    // Walked as the server walks a user's preferences: the first block that sets it decides, and inherit: false ends the walk
    function valueOf(setting: CheckedSetting, paths: string[]): { value: unknown } | undefined {
        for (const path of paths) {
            const block = blockOf(path);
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

    // ---- What the page saves by itself

    /** Sets the options (by their dotted names) for "/", so that they count everywhere. Throws if the browser doesn't keep them. */
    function saveForAll(values: Record<string, unknown>): void {
        const entries = read();
        let root = entries.find(entry => isSamePath(entry.path, '/'));
        if (!root) {
            root = { path: '/', options: {} };
            entries.push(root);
        }
        for (const [name, value] of Object.entries(values)) {
            const [option, property] = name.split('.');
            if (property === undefined)
                root.options[option] = value;
            else
                root.options[option] = { ...(isJsonObject(root.options[option]) ? root.options[option] : {}), [property]: value };
        }
        write(entries);
    }

    // The choices that pages kept under names of their own before there were options, with the option each of them is now and its value there.
    // A choice that is the default isn't taken along (undefined), so that what is set for everyone counts.
    const FORMER_CHOICES: Record<string, (kept: string) => Record<string, unknown>> = {
        'theme': kept => ({ theme: kept === 'light' || kept === 'dark' ? kept : undefined }),
        // In steps of 10 percent from the usual size
        'notes.editorZoom': kept => {
            const steps = parseInt(kept, 10);
            return { zoom: Number.isNaN(steps) || steps === 0 ? undefined : Math.min(200, Math.max(50, 100 + steps * 10)) };
        },
        'notes.simpleEditor': kept => ({ editor: kept === 'true' ? 'simple' : 'code' }),
        'notes.autoSave': kept => ({ autoSave: kept === 'false' ? false : undefined }),
        'notes.archive-options': kept => {
            const { format, level } = JSON.parse(kept);
            const compressionLevel = { min: 0, store: 0, medium: 1, max: 3 }[level as string];
            return { 'downloadArchive.filetype': format === 'zip' ? 'zip' : undefined, 'downloadArchive.compressionLevel': compressionLevel };
        }
    };

    function moveFormerChoices(): void {
        for (const [key, optionsOf] of Object.entries(FORMER_CHOICES)) {
            try {
                const kept = localStorage.getItem(key);
                if (kept === null)
                    continue;
                // Taken away first: one that can't be read isn't tried again on every page
                localStorage.removeItem(key);
                const root = blockOf('/') ?? {};
                const values = Object.entries(optionsOf(kept)).filter(([name, value]) => value !== undefined && !(name.split('.')[0] in root));
                if (values.length > 0)
                    saveForAll(Object.fromEntries(values));
            } catch {
                // Blocked storage, or not what the page had written
            }
        }
    }

    moveFormerChoices();

    window.localPreferences = { STORAGE_KEY, read, write, isSamePath, blockOf, takesValue, valueOf, saveForAll, clear: () => write([]) };
})();

function isJsonObject(value: unknown): value is Record<string, unknown> {
    return typeof value === 'object' && value !== null && !Array.isArray(value);
}
