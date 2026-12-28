// The part of Monaco's API that the scripts use. Monaco itself is loaded by editor.ts (its AMD loader), when a page needs an editor, and
// is served from wwwroot/lib (LibMan). Declared here by hand, so that the build needs no package for it; what a script starts to use is added.

interface MonacoPosition {
    lineNumber: number;
    column: number;
}

interface MonacoRange {
    startLineNumber: number;
    startColumn: number;
    endLineNumber: number;
    endColumn: number;
}

interface MonacoSelection extends MonacoRange {
    /** Where it was started (the anchor). */
    selectionStartLineNumber: number;
    selectionStartColumn: number;
    /** Where the cursor is (the head). */
    positionLineNumber: number;
    positionColumn: number;
}

/** A mark on a range of the text, which moves with the text around it (Monaco's IModelDeltaDecoration). */
interface MonacoDecoration {
    range: MonacoRange;
    options: {
        className?: string;
        /** A class on the text itself (to color it), where className is on a box behind it. */
        inlineClassName?: string;
        hoverMessage?: { value: string };
        /** monaco.editor.TrackedRangeStickiness */
        stickiness?: number;
        zIndex?: number;
    };
}

/** Something shown at a place in the text (Monaco's IContentWidget). */
interface MonacoContentWidget {
    allowEditorOverflow?: boolean;
    getId(): string;
    getDomNode(): HTMLElement;
    /** preference: monaco.editor.ContentWidgetPositionPreference, in the order they are tried. */
    getPosition(): { position: MonacoPosition; preference: number[] } | null;
}

interface MonacoModel {
    getLineContent(lineNumber: number): string;
    getLineCount(): number;
    getLineMaxColumn(line: number): number;
    getAlternativeVersionId(): number;
    getFullModelRange(): MonacoRange;
    /** 1: with line breaks as LF, whatever the text has. */
    getValue(endOfLine?: number): string;
    getValueInRange(range: MonacoRange): string;
    getEOL(): string;
    getValueLength(): number;
    getVersionId(): number;
    getPositionAt(offset: number): MonacoPosition;
    getOffsetAt(position: MonacoPosition): number;
    /** Where the decoration of that id is now (null: it is gone). */
    getDecorationRange(id: string): MonacoRange | null;
    /** Edits that aren't put on the undo stack (others' changes, for a file edited live). */
    applyEdits(edits: MonacoEdit[]): void;
    /** 0: line breaks as LF, 1: as CRLF. */
    setEOL(sequence: number): void;
    dispose(): void;
}

/** What onDidChangeModelContent tells: each change as a range of the text before it. */
interface MonacoContentChange {
    changes: Array<{ rangeOffset: number; rangeLength: number; text: string }>;
    /** The model's version after the change. */
    versionId: number;
}

/** The options of an editor (the ones that are set here). */
interface MonacoEditorOptions {
    theme?: string;
    readOnly?: boolean;
    readOnlyMessage?: { value: string };
    automaticLayout?: boolean;
    wordWrap?: 'on' | 'off';
    fontSize?: number;
    wordBasedSuggestions?: 'off';
    quickSuggestions?: boolean;
    /** smart: only where that changes the text. */
    acceptSuggestionOnEnter?: 'on' | 'smart' | 'off';
    /** selectionMode: whether a suggestion is selected when the list opens by itself. */
    suggest?: { selectionMode?: 'always' | 'never' | 'whenTriggerCharacter' | 'whenQuickSuggestion' };
    useInlineViewWhenSpaceIsLimited?: boolean;
    originalEditable?: boolean;
    lineNumbers?: 'on' | 'off' | ((lineNumber: number) => string);
    minimap?: { enabled: boolean };
    folding?: boolean;
    scrollBeyondLastLine?: boolean;
    /** What pops up isn't cut off at the edge of the editor. */
    fixedOverflowWidgets?: boolean;
}

/** Something shown over the editor, at one of its edges (Monaco's IOverlayWidget). */
interface MonacoOverlayWidget {
    getId(): string;
    getDomNode(): HTMLElement;
    getPosition(): { preference: number } | null;
}

/** What an editor is made with: its options, and the text it starts with (or a model that has it). */
interface MonacoConstructionOptions extends MonacoEditorOptions {
    value?: string;
    language?: string;
    model?: MonacoModel;
}

interface MonacoEdit {
    range: MonacoRange;
    text: string;
    forceMoveMarkers?: boolean;
}

/** Monaco's snippets (its SnippetController2): a text with places that Tab goes through. */
interface MonacoSnippetController {
    /** At the selection. In a place of another snippet, that one goes on after it. */
    insert(snippet: string, options?: { adjustWhitespace?: boolean }): void;
    next(): void;
    cancel(): void;
    isInSnippet(): boolean;
}

/** Monaco's folding (its FoldingController), as far as it tells what is folded. */
interface MonacoFoldingController {
    getFoldingModel(): Promise<{ regions: { length: number; isCollapsed(index: number): boolean } } | null> | null;
}

interface MonacoCodeEditor {
    getContribution<T>(id: string): T | null;
    addCommand(keybinding: number, handler: () => void, context?: string): string | null;
    getOption(option: number): unknown;
    updateOptions(options: MonacoEditorOptions): void;
    getValue(): string;
    setValue(value: string): void;
    focus(): void;
    hasTextFocus(): boolean;
    layout(): void;
    getPosition(): MonacoPosition | null;
    setPosition(position: MonacoPosition): void;
    revealPosition(position: MonacoPosition): void;
    revealPositionInCenter(position: MonacoPosition): void;
    getVisibleRanges(): Array<{ startLineNumber: number; endLineNumber: number }>;
    revealPositionInCenterIfOutsideViewport(position: MonacoPosition): void;
    getSelection(): MonacoSelection | null;
    setSelection(selection: MonacoRange): void;
    getSelections(): MonacoSelection[] | null;
    getModel(): MonacoModel | null;
    trigger(source: string, handlerId: string, payload: unknown): void;
    pushUndoStop(): boolean;
    executeEdits(source: string, edits: MonacoEdit[], endCursorState?: MonacoSelection[] | (() => MonacoSelection[])): boolean;
    onDidChangeModelContent(listener: (e: MonacoContentChange) => void): unknown;
    /** The text of the editor no longer has the focus. */
    onDidBlurEditorText(listener: () => void): unknown;
    getScrollTop(): number;
    setScrollTop(top: number): void;
    /** How far down the line starts, in the scrolled content (px). */
    getTopForLineNumber(lineNumber: number): number;
    onDidScrollChange(listener: () => void): unknown;
    onDidChangeCursorPosition(listener: (e: { position: MonacoPosition }) => void): unknown;
    revealLineInCenter(lineNumber: number): void;
    getDomNode(): HTMLElement | null;
    addOverlayWidget(widget: MonacoOverlayWidget): void;
    removeOverlayWidget(widget: MonacoOverlayWidget): void;
    getTargetAtClientPoint(clientX: number, clientY: number): { position: MonacoPosition | null } | null;
    /** Replaces the decorations of the old ids with the new ones; the ids of the new ones. */
    deltaDecorations(oldIds: string[], decorations: MonacoDecoration[]): string[];
    onDidChangeCursorSelection(listener: () => void): unknown;
    addContentWidget(widget: MonacoContentWidget): void;
    layoutContentWidget(widget: MonacoContentWidget): void;
    removeContentWidget(widget: MonacoContentWidget): void;
    onDidDispose(listener: () => void): unknown;
    /** (Not the model that was made for it.) */
    dispose(): void;
}

interface MonacoDiffEditor {
    setModel(model: { original: MonacoModel; modified: MonacoModel }): void;
    getOriginalEditor(): MonacoCodeEditor;
    getModifiedEditor(): MonacoCodeEditor;
    onDidDispose(listener: () => void): unknown;
    updateOptions(options: MonacoEditorOptions): void;
}

/** A suggestion while typing (Monaco's CompletionItem). */
interface MonacoCompletionItem {
    label: { label: string; description?: string };
    /** monaco.languages.CompletionItemKind: its icon. */
    kind: number;
    insertText: string;
    /** What is replaced, up to the cursor. What is typed there is what is looked for. */
    range: MonacoRange;
    filterText?: string;
    sortText?: string;
    /** Runs once it was taken. */
    command?: { id: string; title: string };
}

interface MonacoCompletionProvider {
    triggerCharacters?: string[];
    provideCompletionItems(model: MonacoModel, position: MonacoPosition, context: { triggerCharacter?: string },
        cancelled: { onCancellationRequested(listener: () => void): unknown }): Promise<{ suggestions: MonacoCompletionItem[]; incomplete?: boolean } | null>;
}

/** How a language is colored (Monaco's IMonarchLanguage), as far as it is added to here. */
interface MonacoMonarchLanguage {
    tokenizer: { root: unknown[]; [state: string]: unknown[] };
}

interface MonacoApi {
    KeyCode: { Escape: number; Enter: number; KeyZ: number; Tab: number; KeyG: number; Comma: number; LeftArrow: number; RightArrow: number };
    KeyMod: { Alt: number; CtrlCmd: number };
    Range: new (startLineNumber: number, startColumn: number, endLineNumber: number, endColumn: number) => MonacoRange;
    Selection: new (startLineNumber: number, startColumn: number, endLineNumber: number, endColumn: number) => MonacoSelection;
    Uri: { parse(value: string): unknown };
    editor: {
        EditorOption: { wordWrap: number; lineHeight: number };
        OverlayWidgetPositionPreference: { TOP_CENTER: number };
        ContentWidgetPositionPreference: { EXACT: number };
        TrackedRangeStickiness: {
            AlwaysGrowsWhenTypingAtEdges: number; NeverGrowsWhenTypingAtEdges: number;
            GrowsOnlyWhenTypingBefore: number; GrowsOnlyWhenTypingAfter: number;
        };
        defineTheme(name: string, theme: { base: string; inherit: boolean; rules: object[]; colors: Record<string, string> }): void;
        setTheme(theme: string): void;
        colorize(text: string, language: string, options: object): Promise<string>;
        setModelMarkers(model: MonacoModel, owner: string, markers: object[]): void;
        create(element: HTMLElement, options: MonacoConstructionOptions): MonacoCodeEditor;
        createDiffEditor(element: HTMLElement, options: MonacoEditorOptions): MonacoDiffEditor;
        createModel(value: string, language?: string, uri?: unknown): MonacoModel;
    };
    languages: {
        /** The loader isn't in Monaco's own typings: it gives what colors the language. */
        getLanguages(): Array<{ id: string; loader?: () => Promise<{ language: MonacoMonarchLanguage }> }>;
        setMonarchTokensProvider(language: string, provider: MonacoMonarchLanguage): unknown;
        CompletionItemKind: { Reference: number; Folder: number; File: number; Field: number; Variable: number; EnumMember: number };
        registerCompletionItemProvider(language: string, provider: MonacoCompletionProvider): unknown;
        registerFoldingRangeProvider(language: string, provider: { provideFoldingRanges(model: MonacoModel): TextLines[] }): unknown;
        json: { jsonDefaults: { readonly diagnosticsOptions: object; setDiagnosticsOptions(options: object): void } };
    };
}

declare var monaco: MonacoApi;

/** What Monaco's modules are defined with (loader.js). Other libraries only look at `amd`. */
declare const define: { amd?: object };

/** Monaco's AMD loader (loader.js). */
declare const require: {
    (modules: string[], onLoad: () => void, onError: (error: unknown) => void): void;
    config(options: { paths: Record<string, string> }): void;
};
