// The text editor (Monaco) of the pages that edit text: a file, and the permissions of an entry.
//
//   createEditor(element, {
//       basePath,         where Monaco is served from (the folder with loader.js)
//       value, language,  what it starts with, and how that is highlighted
//       uri,              if given, the editor edits a model of that name (needed to tie a JSON schema to it, see onBeforeCreate)
//       readOnly, readOnlyMessage,
//       isSmall           for one of a few lines, in a dialog: without what takes room, and what pops up may be larger than it
//       suggestsWords     false leaves out the suggestions of words of the text while typing (in prose they are more in the way than of help)
//       onBeforeCreate    function(monaco), called before the editor is made, e.g. to set up a language
//   })                    returns a promise of the editor
//
//   createDiffEditor(element, { basePath, original, modified, language, readOnlyMessage })
//                         the two texts next to each other (inline where there isn't room), read-only; returns a promise of the diff editor
//
// Every editor gets the same keys: Escape leaves it, Alt+Z toggles word wrap, Ctrl+Plus/Minus/0 (and Ctrl+scroll) zoom the editor (not the page)
// while it is focused.
//
// The zoom is shared by all editors of the page, also by text fields that are editors (see bindZoomKeys). It is the option `zoom`
// (page-options.ts): zooming is saved as a local preference, and does nothing where the configuration or the address sets it.
//   editorZoom.zoomIn(), zoomOut(), reset()
//   editorZoom.factor             1 is the usual size
//   editorZoom.canZoomIn, canZoomOut
//   editorZoom.onChange(listener) called with the factor now and on every change, until what it returns is called
//   editorZoom.bindZoomKeys(element)  Ctrl+Plus/Minus/0 and Ctrl+scroll on that element zoom
// The zoom buttons of the toolbar, if the page has them, are disabled at the limits, and where the zoom can't be changed. So this script comes
// after the toolbar.
//
// Monaco's loader defines a global AMD `define`, which makes the Bootstrap bundle register as a module
// instead of setting window.bootstrap. So Monaco is only loaded once all page scripts (incl. Bootstrap) have run.
(function () {
    const texts = textsOf('editor-texts');
    const ZOOM_STEP = 0.1;
    const MIN_ZOOM_LEVEL = -5;
    const MAX_ZOOM_LEVEL = 10;
    const MONACO_FONT_SIZE = 14; // explicit, as Monaco's own default differs between systems

    // The zoom in steps of ZOOM_STEP, so that zooming in and out again gives exactly the size it was
    let zoomLevel = Math.round(((pageOptions.value('zoom') as number) / 100 - 1) / ZOOM_STEP);
    const zoomDisabledReason = pageOptions.disabledReason('zoom');
    const zoomListeners: ((factor: number) => void)[] = [];

    function setZoomLevel(level: number): void {
        level = Math.min(MAX_ZOOM_LEVEL, Math.max(MIN_ZOOM_LEVEL, level));
        if (level === zoomLevel || zoomDisabledReason !== null)
            return;
        zoomLevel = level;
        pageOptions.save({ zoom: Math.round(window.editorZoom.factor * 100) });
        for (const listener of zoomListeners)
            listener(window.editorZoom.factor);
    }

    // Is the key Plus, Minus or 0, with Ctrl (and Shift or not, as Plus needs Shift on some layouts)?
    function zoomKeyAction(e: KeyboardEvent): 'in' | 'out' | 'reset' | null {
        if (!(e.ctrlKey || e.metaKey) || e.altKey)
            return null;
        if (e.key === '+' || e.key === '=' || e.code === 'NumpadAdd')
            return 'in';
        if (e.key === '-' || e.code === 'NumpadSubtract')
            return 'out';
        if (e.key === '0' || e.code === 'Numpad0')
            return 'reset';
        return null;
    }

    window.editorZoom = {
        get factor() { return 1 + zoomLevel * ZOOM_STEP; },
        get canZoomIn() { return zoomLevel < MAX_ZOOM_LEVEL; },
        get canZoomOut() { return zoomLevel > MIN_ZOOM_LEVEL; },
        zoomIn() { setZoomLevel(zoomLevel + 1); },
        zoomOut() { setZoomLevel(zoomLevel - 1); },
        reset() { setZoomLevel(0); },
        onChange(listener) {
            zoomListeners.push(listener);
            listener(this.factor);
            return () => { zoomListeners.splice(zoomListeners.indexOf(listener), 1); };
        },
        bindZoomKeys(element) {
            element.addEventListener('keydown', function (e) {
                const action = zoomKeyAction(e as KeyboardEvent);
                if (!action)
                    return;
                e.preventDefault();
                e.stopPropagation();
                if (action === 'in')
                    window.editorZoom.zoomIn();
                else if (action === 'out')
                    window.editorZoom.zoomOut();
                else
                    window.editorZoom.reset();
            }, true);
            // Instead of the browser's zoom of the whole page
            element.addEventListener('wheel', function (e) {
                const wheel = e as WheelEvent;
                if (!wheel.ctrlKey || wheel.deltaY === 0)
                    return;
                e.preventDefault();
                e.stopPropagation();
                if (wheel.deltaY < 0)
                    window.editorZoom.zoomIn();
                else
                    window.editorZoom.zoomOut();
            }, { capture: true, passive: false });
        }
    };

    // The zoom buttons of the toolbar (ToolbarButton.ZoomIn/ZoomOut), on the pages that have them
    onClickOf('zoom-in-button', () => window.editorZoom.zoomIn());
    onClickOf('zoom-out-button', () => window.editorZoom.zoomOut());
    window.editorZoom.onChange(function () {
        const zoomInButton = document.getElementById('zoom-in-button');
        const zoomOutButton = document.getElementById('zoom-out-button');
        if (zoomInButton)
            setButtonDisabled(zoomInButton, zoomDisabledReason ?? (window.editorZoom.canZoomIn ? null : texts.zoomedInFully));
        if (zoomOutButton)
            setButtonDisabled(zoomOutButton, zoomDisabledReason ?? (window.editorZoom.canZoomOut ? null : texts.zoomedOutFully));
    });

    let loading: Promise<void> | null = null;

    function loadMonaco(basePath: string): Promise<void> {
        if (loading)
            return loading;

        // Absolute, as Monaco's web workers (which do the work for JSON, among others) are started from a blob: a relative path means nothing to them
        const base = new URL(basePath, document.baseURI).href.replace(/\/+$/, '');

        loading = new Promise<void>(function (resolve, reject) {
            function load() {
                const loader = document.createElement('script');
                loader.src = base + '/loader.js';
                loader.onload = function () {
                    require.config({ paths: { vs: base } });
                    require(['vs/editor/editor.main'], function () {
                        // (A page may load other libraries later, such as those for math and diagrams: they are to be found on window)
                        define.amd = undefined;
                        defineMidnight();
                        resolve();
                    }, reject);
                };
                loader.onerror = reject;
                document.head.appendChild(loader);
            }

            if (document.readyState === 'loading')
                document.addEventListener('DOMContentLoaded', load);
            else
                load();
        });
        return loading;
    }

    function bindKeys(editor: MonacoCodeEditor): void {
        // Escape leaves the editor, unless Monaco needs it to close a widget or drop extra cursors
        editor.addCommand(monaco.KeyCode.Escape, function () {
            (document.activeElement as HTMLElement).blur();
        }, '!findWidgetVisible && !suggestWidgetVisible && !parameterHintsVisible && !inSnippetMode && !renameInputVisible && !hasMultipleSelections && !editorHasSelection');

        // Alt+Z toggles word wrap
        editor.addCommand(monaco.KeyMod.Alt | monaco.KeyCode.KeyZ, function () {
            const isOn = editor.getOption(monaco.editor.EditorOption.wordWrap) !== 'off';
            editor.updateOptions({ wordWrap: isOn ? 'off' : 'on' });
        });
    }

    // Monaco's theme follows that of the page (see theme.ts); it is global to all editors
    const MONACO_THEMES: Record<Theme, string> = { light: 'vs', dark: 'vs-dark', midnight: 'midnight' };
    const monacoTheme = () => MONACO_THEMES[window.getTheme()];

    // Monaco's dark theme on black; what it has over the text (suggestions, the search) is as dark as the rest of the page
    function defineMidnight(): void {
        monaco.editor.defineTheme('midnight', {
            base: 'vs-dark',
            inherit: true,
            rules: [],
            colors: { 'editor.background': '#000000', 'editorWidget.background': '#101214' }
        });
    }

    window.addEventListener('themechange', function () {
        if (window.monaco)
            monaco.editor.setTheme(monacoTheme());
    });

    window.createEditor = async function (element, options) {
        await loadMonaco(options.basePath);
        if (options.onBeforeCreate)
            options.onBeforeCreate(monaco);

        const settings: MonacoConstructionOptions = {
            theme: monacoTheme(),
            readOnly: Boolean(options.readOnly),
            readOnlyMessage: { value: options.readOnlyMessage || '' },
            automaticLayout: true,
            wordWrap: 'on',
            fontSize: Math.round(MONACO_FONT_SIZE * window.editorZoom.factor)
            // Monaco's own zoom (mouseWheelZoom, its zoom actions) is left off: it isn't kept, and would add to this one
        };
        if (options.suggestsWords === false) {
            settings.wordBasedSuggestions = 'off';
            settings.quickSuggestions = false; // nor anything else popping up by itself
        }
        if (options.isSmall) {
            settings.fixedOverflowWidgets = true;
            settings.minimap = { enabled: false };
            settings.lineNumbers = 'off';
            settings.folding = false;
            settings.scrollBeyondLastLine = false;
        }
        if (options.uri)
            settings.model = monaco.editor.createModel(options.value, options.language, monaco.Uri.parse(options.uri));
        else {
            settings.value = options.value;
            settings.language = options.language;
        }

        const editor = monaco.editor.create(element, settings);
        bindKeys(editor);
        followZoom(element, editor);
        return editor;
    };

    window.createDiffEditor = async function (element, options) {
        await loadMonaco(options.basePath);

        const editor = monaco.editor.createDiffEditor(element, {
            theme: monacoTheme(),
            readOnly: true,
            originalEditable: false,
            readOnlyMessage: { value: options.readOnlyMessage || '' },
            automaticLayout: true,
            wordWrap: 'on',
            useInlineViewWhenSpaceIsLimited: true,
            fontSize: Math.round(MONACO_FONT_SIZE * window.editorZoom.factor)
        });
        editor.setModel({
            original: monaco.editor.createModel(options.original, options.language),
            modified: monaco.editor.createModel(options.modified, options.language)
        });
        // Each side is an editor of its own, and gets the keys of one
        bindKeys(editor.getOriginalEditor());
        bindKeys(editor.getModifiedEditor());
        followZoom(element, editor);
        return editor;
    };

    // The editor's text follows the zoom of the page's editors, and its keys zoom it
    function followZoom(element: HTMLElement, editor: MonacoCodeEditor | MonacoDiffEditor): void {
        window.editorZoom.bindZoomKeys(element);
        const stop = window.editorZoom.onChange(function (factor) {
            editor.updateOptions({ fontSize: Math.round(MONACO_FONT_SIZE * factor) });
        });
        editor.onDidDispose(stop);
    }
})();
