// The options the page applies itself (theme, editor, zoom, autoSave, downloadArchive), as they apply on this page: what the server decided
// (#page-options), with the local preferences (local-preferences.ts) where they come first, and what only the browser can infer.
//
//   pageOptions.entryPath                    the path of the page's entry, as in the local preferences
//   pageOptions.value('zoom')                what applies now
//   pageOptions.disabledReason('zoom')       why the page can't set it otherwise (forced, or set in the address), or null
//   pageOptions.localCounts('zoom')          whether a local preference for it counts (not while the user has disabled their preferences)
//   pageOptions.save({ zoom: 120 })          what the user chose on the page, as a local preference for everywhere, or where that doesn't
//                                            count, for this page only
//   pageOptions.inferred('theme')            what the browser can tell the option is where it is left to the app, or undefined
//   pageOptions.onInferredChange('theme', f) calls f when that changes (the system's theme)
//
// This script is loaded in the head, before the theme is set.
(function () {
    interface PageSetting extends CheckedSetting {
        value: unknown;
        automatic: boolean;
        disabledReason: string | null;
        localCounts: boolean;
    }

    const options: { paths: string[]; settings: PageSetting[] } = JSON.parse(document.getElementById('page-options')!.textContent!);

    // What was chosen on this page where a local preference wouldn't count: gone with the page
    const chosenHere = new Map<string, unknown>();

    // What the browser can tell by itself (docs/preferences/editing.md): the system's theme, and a phone (a touch screen narrower than 768 pixels)
    const inferences: Record<string, { query: MediaQueryList; matching: string; otherwise: string }> = {
        theme: { query: window.matchMedia('(prefers-color-scheme: dark)'), matching: 'dark', otherwise: 'light' },
        editor: { query: window.matchMedia('(pointer: coarse) and (max-width: 767.98px)'), matching: 'simple', otherwise: 'code' }
    };

    function settingOf(name: string): PageSetting {
        const setting = options.settings.find(setting => setting.name === name);
        if (!setting)
            throw new Error('No option of the page: ' + name);
        return setting;
    }

    function inferred(name: string): string | undefined {
        const inference = inferences[name];
        return inference && (inference.query.matches ? inference.matching : inference.otherwise);
    }

    function value(name: string): unknown {
        if (chosenHere.has(name))
            return chosenHere.get(name);
        const setting = settingOf(name);
        const local = setting.disabledReason === null && setting.localCounts ? localPreferences.valueOf(setting, options.paths) : undefined;
        if (local && local.value !== null)
            return local.value;
        // (Set to automatic by a local preference, it is no longer what the server decided)
        if (local || setting.automatic)
            return inferred(name) ?? setting.default;
        return setting.value;
    }

    // Only what isn't so already: what applies from elsewhere (the configuration, say) isn't made a local preference
    function save(values: Record<string, unknown>): void {
        const changed = Object.entries(values).filter(([name, chosen]) => settingOf(name).disabledReason === null && chosen !== value(name));
        for (const [name, chosen] of changed)
            if (!settingOf(name).localCounts)
                chosenHere.set(name, chosen);
        const kept = changed.filter(([name]) => settingOf(name).localCounts);
        if (kept.length === 0)
            return;
        try {
            localPreferences.saveForAll(Object.fromEntries(kept));
        } catch {
            // Blocked storage, private mode: then the choice just isn't kept
        }
    }

    window.pageOptions = {
        entryPath: options.paths[0],
        value,
        disabledReason: name => settingOf(name).disabledReason,
        // (Also asked of an option that is an object, by its name alone)
        localCounts: name => options.settings.some(setting => setting.localCounts && (setting.name === name || setting.name.startsWith(name + '.'))),
        save,
        inferred,
        onInferredChange: (name, listener) => inferences[name].query.addEventListener('change', listener)
    };
})();
