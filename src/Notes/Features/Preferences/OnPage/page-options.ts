// The options the page applies itself (theme, editor, zoom, autoSave, downloadArchive), as they apply on this page: what the server decided
// (#page-options), with the local preferences (local-preferences.ts) where they come first, and what only the browser can infer.
//
//   pageOptions.entryPath                    the path of the page's entry, as in the local preferences
//   pageOptions.value('zoom')                what applies now
//   pageOptions.disabledReason('zoom')       why the page can't set it otherwise (forced, or set in the address), or null
//   pageOptions.save({ zoom: 120 })          what the user chose on the page, as a local preference for everywhere
//   pageOptions.inferred('theme')            what the browser can tell the option is where it is left to the app, or undefined
//   pageOptions.onInferredChange('theme', f) calls f when that changes (the system's theme)
//
// This script is loaded in the head, before the theme is set.
(function () {
    interface PageSetting extends CheckedSetting {
        value: unknown;
        automatic: boolean;
        disabledReason: string | null;
    }

    const options: { paths: string[]; settings: PageSetting[] } = JSON.parse(document.getElementById('page-options')!.textContent!);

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
        const setting = settingOf(name);
        const local = setting.disabledReason === null ? localPreferences.valueOf(setting, options.paths) : undefined;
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
        if (changed.length === 0)
            return;
        try {
            localPreferences.saveForAll(Object.fromEntries(changed));
        } catch {
            // Blocked storage, private mode: then the choice just isn't kept
        }
    }

    window.pageOptions = {
        entryPath: options.paths[0],
        value,
        disabledReason: name => settingOf(name).disabledReason,
        save,
        inferred,
        onInferredChange: (name, listener) => inferences[name].query.addEventListener('change', listener)
    };
})();
