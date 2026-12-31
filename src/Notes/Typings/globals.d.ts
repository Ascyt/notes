// What the scripts of the components share. They are plain scripts, not modules: the pages load them one by one, and what one offers
// the others is a property of window (`window.notify = …` in _Toasts.ts, `notify(…)` where it is used). Each of them is declared once here,
// with its type, so that both ways of writing it are checked.

// ---- Types the server and the scripts agree on ----

type Theme = 'light' | 'dark' | 'midnight';

/** The texts of a component (see textsOf): every public string property of its texts class, by its name in camelCase. */
type Texts = Record<string, string>;

/** What long work is doing (WorkStatus of the server, see describeProgress). */
interface WorkStatus {
    phase: string;
    /** The number of the step it is at (from 1), of `steps`. */
    step: number;
    steps: number;
    /** How much of the step is done (0 to 1); null where that can't be told. */
    fraction: number | null;
    files: number;
    totalFiles: number;
    bytes: number;
    totalBytes: number;
    /** Whether it waits (`phase` says for what), rather than being at its step. */
    isWaiting?: boolean;
    waitingFor?: string | null;
    /** Whether it can't be cancelled any more. */
    isFinishing?: boolean;
}

/** A running storage operation, as the server lists it (the live message 'operations'). */
interface RunningOperation {
    id: string;
    partOf: string | null;
    title: string;
    directory: string;
    user: string;
    cancelling: boolean;
    canCancel: boolean;
    status: WorkStatus;
    /** Those of the page's directory that it works on. */
    entries: EntryInWork[];
}

/** An entry of the page's directory that a storage operation works on, or that is on its way there. */
interface EntryInWork {
    path: string;
    name: string;
    isArriving: boolean;
}

/** The marks of those (_EntriesInWork.ts), on the page of a directory. */
interface EntriesInWork {
    /**
     * The operation of that id is done: loads the listing again if it worked on something here, once nothing on the page is lost by that.
     * Whether that is now, and the message is shown after it.
     */
    done(id: string, message: string, kind: string): boolean;
}

/** The operations that run now and the user may see (_Operations.ts). */
interface RunningOperations {
    find(id: string): RunningOperation | undefined;
    /** What runs as a part of it, the most recent first. */
    partsOf(id: string): RunningOperation[];
    /** Runs the handler each time the server told them. */
    onChange(handler: () => void): void;
    /** Asks the server to cancel it; says so if it can't be. */
    cancel(id: string): Promise<void>;
    /** Whether it was seen being cancelled, also once it is over. */
    wasCancelled(id: string): boolean;
    /** How its button Cancel is: whether it can be used, and why not. */
    showCancel(button: HTMLButtonElement, operation: RunningOperation): void;
}

/** What covers the page while something runs (whileBusy): how far it got. */
interface BusyCover {
    /** Shows its bar and what it does; null: only that it runs. */
    show(status: WorkStatus | null): void;
    /** Shows the operation of that id from now on, with Cancel. */
    follow(operationId: string): void;
}

interface BusyOptions {
    /** The page is covered until the work is done. */
    blockPage?: boolean;
    /** What is going on, shown on the cover. */
    message?: string;
}

/** A message that is shown by the page that comes after this one (see notifyAfterNavigation). */
interface QueuedNotification {
    message: string;
    kind?: string;
}

/** A place in a text, as the editors count it: both from 1. */
interface TextPlace {
    line: number;
    column: number;
}

/** Where an editor starts: a place, and the rendered text before it where the address names a character inside a block. */
interface StartPlace extends TextPlace {
    before?: string;
    /** The last line that what is rendered is from, if that is known: the text isn't looked for below it. */
    lastLine?: number;
}

/** What Enter does in a list (see markdown-lists.ts): put this text in place of the line break, or take the empty item's marker away (what is
 *  after its indent). */
type EnterAction = { endsList: true; indent: string } | { endsList?: false; text: string; numbered: NumberedItem | null };

/** An item of a list with written numbers. */
interface NumberedItem {
    indent: string;
    number: number;
    delimiter: string;
}

/** A change in one of the lines below the cursor (0 is the next one), from and to a place in that line. */
interface LineEdit {
    line: number;
    from: number;
    to: number;
    text: string;
}

// ---- Uploads ----

/** A file of an upload, as it is kept in the browser's storage (see upload-operation.ts). */
interface StoredUploadFile {
    name: string;
    /** The directories it goes into, inside the one that is uploaded to ("photos/2026"), if any. */
    folder?: string;
    size: number;
    lastModified: number;
    unzip: boolean;
    /** 'skipped' is a file that was there already. */
    state: 'todo' | 'done' | 'skipped';
    /** What the server has of it: the id of the upload and how far it got. */
    id: string | null;
    offset: number;
}

interface StoredUpload {
    directory: string;
    files: StoredUploadFile[];
    /** When a tab last said that it works on it (where there are no browser locks). */
    beat?: number;
}

interface UploadFileOptions {
    directory: string;
    name?: string;
    folder?: string;
    chunkSize: number;
    texts: Texts;
    onBytes?: (bytes: number, offset: number) => void;
    onPhase?: (phase: 'sending' | 'retrying' | 'placing') => void;
    unzip?: boolean;
    /** With unzip: the names of the app's own files that are to come in. */
    ownFiles?: string[];
    signal?: AbortSignal;
    resume?: { id: string; offset: number } | null;
    onStarted?: (id: string) => void;
}

/** Why an upload stopped. */
interface UploadError extends Error {
    /** What the server answered, if it did. */
    status?: number;
    /** The server has nothing of it any more. */
    isDiscarded?: boolean;
    /** The server doesn't take this file, and said why. */
    isRefused?: boolean;
    /** Nothing of it is there though it wasn't refused: cleared after a while, or how it ended was forgotten. */
    isGone?: boolean;
}

interface UploadChunks {
    uploadFile(file: File, options: UploadFileOptions): Promise<string>;
    abort(directory: string, id: string): void;
}

/** A file that was picked or dropped, with the directories it was in. */
interface PickedFile {
    file: File;
    folder: string;
}

interface UploadFiles {
    ofInput(input: HTMLInputElement): PickedFile[];
    ofDrop(dataTransfer: DataTransfer): Promise<PickedFile[]>;
    leaveOut(files: PickedFile[], names: string[]): PickedFile[];
}

/** A file of the upload dialog: the file itself (null while it has to be picked again) with what is kept of it in the storage. */
interface UploadItem extends StoredUploadFile {
    file: File | null;
    /** Why it couldn't be uploaded. */
    error?: string;
    /** Of an archive: the names of the app's own files in it, once that is known. */
    ownFiles?: string[];
}

interface UploadArchives {
    /** The names of the app's own files in the archive (which isn't uploaded for that), out of all there are. */
    ownFilesIn(file: File, directory: string, all: string[]): Promise<string[]>;
}

/** The boxes for the app's own files in an archive (own-file-choices.ts). */
interface OwnFileChoices {
    ticked(part: HTMLElement): string[];
    unticked(part: HTMLElement): string[];
    show(part: HTMLElement, names: ReadonlySet<string>): void;
}

interface UploadListOptions {
    texts: Texts;
    isUploading: boolean;
    isUnzippable(item: UploadItem): boolean;
    onUnzipChanged(): void;
    onRemove(items: UploadItem[]): void;
}

interface UploadList {
    render(list: HTMLElement, items: UploadItem[], options: UploadListOptions): void;
}

/** A file that is being uploaded now. */
interface UploadStep {
    item: UploadItem;
    phase: 'comparing' | 'sending' | 'retrying' | 'placing';
}

interface UploadQueueOptions {
    directory: string;
    chunkSize: number;
    texts: Texts;
    signal: AbortSignal;
    /** Those of the app's own files in the archives that are to come in. */
    ownFiles: string[];
    /** Something changed: what is being uploaded now, the one begun first at the start. */
    onChange(running: readonly UploadStep[]): void;
}

interface UploadQueue {
    /** Uploads those that are to be uploaded, until all are, or it stops (cancelled, or an error that is not about one file). */
    run(items: UploadItem[], options: UploadQueueOptions): Promise<void>;
}

interface UploadOperation {
    load(): StoredUpload | null;
    save(operation: StoredUpload): void;
    clear(): void;
    hold(current: () => StoredUpload): () => void;
    takeResume(): string | null;
    discard(operation: StoredUpload): void;
    isFinished(operation: StoredUpload): boolean;
}

// ---- Archives and passwords ----

/** What the archive dialog is opened for (see _ArchiveModal.ts). */
type ArchiveRequest = { kind: 'directory' } | { kind: 'selection'; version: number };

interface ArchiveDownload {
    open(what: ArchiveRequest, button?: HTMLElement): Promise<void>;
}

interface ArchiveUnzipping {
    /** Asks until the archived folder is unzipped: null once it is, otherwise what went wrong. */
    waitUntilUnzipped(address: string, cover: BusyCover): Promise<string | null>;
    /** Sends the zip request (?zip, ?zip=entry) and goes where the page is to go then; the button spins meanwhile. */
    zipAndLeave(query: string, button: HTMLElement): Promise<void>;
}

interface PasswordPrompt {
    /** Asks for the password of the entry; resolves to whether it was unlocked. */
    ask(address: string): Promise<boolean>;
}

// ---- Editors ----

interface EditorZoom {
    readonly factor: number;
    readonly canZoomIn: boolean;
    readonly canZoomOut: boolean;
    zoomIn(): void;
    zoomOut(): void;
    reset(): void;
    onChange(listener: (factor: number) => void): () => void;
    bindZoomKeys(element: HTMLElement): void;
}

interface CreateEditorOptions {
    basePath: string;
    value: string;
    language: string;
    uri?: string;
    readOnly?: boolean;
    readOnlyMessage?: string;
    suggestsWords?: boolean;
    isSmall?: boolean;
    onBeforeCreate?: (monaco: MonacoApi) => void;
}

interface CreateDiffEditorOptions {
    basePath: string;
    original: string;
    modified: string;
    language: string;
    readOnlyMessage?: string;
}

interface TextIndent {
    indent(text: string, selection: TextSelection): TextChange;
    indentLines(text: string, selection: TextSelection): TextChange;
    outdent(text: string, selection: TextSelection): TextChange;
}

/** A part of the text before a change that something else was put in the place of (as Monaco tells it). */
interface EditorChange {
    rangeOffset: number;
    rangeLength: number;
    text: string;
}

interface MarkedPart {
    start: number;
    end: number;
    className: string;
}

interface SimpleEditor {
    readonly view: CodeMirrorView;
    readonly element: HTMLElement;
    getText(): string;
    setText(text: string): void;
    applyRemote(operation: TextOperation): void;
    apply(change: TextChange): void;
    getSelection(): TextSelection & { isBackward: boolean };
    select(start: number, end: number): void;
    focus(): void;
    addKeys(bindings: CodeMirrorKey[]): void;
    mark(parts: MarkedPart[]): void;
    isCursorInView(): boolean;
    revealCursor(): void;
    onChange(listener: (lengthBefore: number, changes: EditorChange[]) => void): void;
    onCursorMove(listener: () => void): void;
}

interface MarkdownLists {
    onEnter(before: string, after: string): EnterAction | null;
    isInList(text: string, offset: number): boolean;
    bindToSimple(editor: SimpleEditor): void;
    bindToMonaco(editor: MonacoCodeEditor): void;
    onTabInMonaco(editor: MonacoCodeEditor): void;
}

// ---- Markup of a Markdown file (Features/Editor/MarkdownMarkup): places are offsets in a text whose line breaks are \n ----

/** What is selected; the cursor where both are the same. */
interface TextSelection {
    start: number;
    end: number;
}

interface TextEdit {
    from: number;
    to: number;
    text: string;
}

/** The edits, sorted and not overlapping, all with the places of the text before them, and what is selected after them. */
interface TextChange {
    edits: TextEdit[];
    selection: TextSelection;
    /** What is left to fill in of the text, where that is a single edit. The code editor goes through it with Tab. */
    places?: TextPlaces;
}

interface TextPlaces {
    /** Where they are in the text of the edit, in order. */
    offsets: number[];
    /** Shown with a frame around the text of the edit. */
    isFramed: boolean;
    /** The text of the edit goes again if nothing is filled in. */
    removesWhenEmpty: boolean;
}

/** A part of the text, without its end. */
interface TextPiece {
    from: number;
    to: number;
}

type MarkdownMark = 'bold' | 'italic' | 'underline' | 'strikethrough' | 'highlight' | 'code' | 'subscript' | 'superscript';
type MarkdownSpanType = MarkdownMark | 'math' | 'link' | 'image';
type MarkdownLineKind = `heading-${1 | 2 | 3 | 4 | 5 | 6}` | 'numbered-list' | 'bullet-list' | 'task-list' | 'quote' | 'code-block';
type MarkdownInsertion = 'table' | 'line' | 'alert' | 'box' | 'math' | 'diagram' | 'footnote' | 'caption' | 'abbreviation' | 'field'
    | 'longer-field' | 'in-place';

/** A text between marks, with where its marks are. */
interface MarkdownSpan {
    type: MarkdownSpanType;
    openFrom: number;
    openTo: number;
    closeFrom: number;
    closeTo: number;
}

/** A block of code or math, with the lines of its fences. */
interface MarkdownBlock extends TextPiece {
    kind: 'code' | 'math';
    opening: TextPiece;
    /** Null for one that goes on to the end of the file. */
    closing: TextPiece | null;
}

/** What is before the text of a line. */
interface MarkdownLineStart {
    quote: string;
    indent: string;
    marker: string;
}

/** Lines are counted from 0. */
interface MarkdownHeading {
    line: number;
    level: number;
}

interface MarkdownOutline {
    headings: MarkdownHeading[];
    dividers: number[];
}

interface MarkdownStructure {
    blocksOf(text: string): MarkdownBlock[];
    outlineOf(text: string): MarkdownOutline;
    blockAt(text: string, offset: number): MarkdownBlock | null;
    paragraphs(text: string, from: number, to: number): TextPiece[];
    spansIn(text: string, piece: TextPiece): MarkdownSpan[];
    splitLine(line: string): MarkdownLineStart;
}

interface MarkdownMarks {
    activeAt(text: string, selection: TextSelection): Set<MarkdownSpanType>;
    toggle(text: string, selection: TextSelection, type: MarkdownMark): TextChange;
    /** Where a place is after the edits; text put in right at it comes before it if `goesPast`. */
    mapOffset(edits: TextEdit[], offset: number, goesPast: boolean): number;
}

interface MarkdownLines {
    activeAt(text: string, selection: TextSelection): Set<MarkdownLineKind>;
    toggle(text: string, selection: TextSelection, kind: MarkdownLineKind): TextChange;
}

interface MarkdownInsert {
    link(text: string, selection: TextSelection): TextChange;
    insert(text: string, selection: TextSelection, what: MarkdownInsertion): TextChange;
}

declare var markdownStructure: MarkdownStructure;
declare var markdownMarks: MarkdownMarks;
declare var markdownLines: MarkdownLines;
declare var markdownInsert: MarkdownInsert;

/** What is left to fill in of written markup, in the code editor (markdown-boxes.ts). */
interface MarkdownBoxes {
    bind(editor: MonacoCodeEditor): void;
    insert(editor: MonacoCodeEditor, range: MonacoRange, text: string, places: TextPlaces): void;
}

declare var markdownBoxes: MarkdownBoxes;

/** The first and the last line of a part of the text, counted from 1. */
interface TextLines {
    start: number;
    end: number;
}

interface MarkdownFolding {
    rangesOf(text: string): TextLines[];
    register(): void;
}

declare var markdownFolding: MarkdownFolding;
declare var markdownHighlighting: { register(): Promise<void> };

interface EditorFolding {
    bind(editor: MonacoCodeEditor): void;
    toggleAll(editor: MonacoCodeEditor): Promise<void>;
}

declare var editorFolding: EditorFolding;

/** The editor of a file that is shown, code or simple (shown-editor.ts). */
interface ShownEditor {
    isSimple(): boolean;
    /** Null while the code editor is still loading. */
    read(): { text: string; selection: TextSelection } | null;
    apply(change: TextChange): void;
    focus(): void;
    rangeIn(editor: MonacoCodeEditor, start: number, end: number): MonacoRange;
}

/** As the server tells it (EditorReferences.cs). The colors are null for the usual one. */
interface ColoredReference {
    start: number;
    end: number;
    isFound: boolean;
    onLight: string | null;
    onDark: string | null;
}

interface EditorReferences {
    start(options: { text: string; references: ColoredReference[]; asksServer: boolean }): void;
    bindToMonaco(editor: MonacoCodeEditor): void;
    bindToSimple(editor: SimpleEditor): void;
    update(): void;
}

declare var editorReferences: EditorReferences;

/** How a reference that is being typed can go on, as the server tells it (ReferenceSuggestions.cs). */
interface ReferenceSuggestion {
    start: number;
    text: string;
    kind: 'Keyword' | 'Directory' | 'File' | 'Section' | 'Variable' | 'Type';
    detail: string | null;
}

interface ReferenceSuggestions {
    bind(editor: MonacoCodeEditor): void;
}

declare var referenceSuggestions: ReferenceSuggestions;

interface EditorToolbar {
    bindToMonaco(editor: MonacoCodeEditor): void;
    update(): void;
}

declare var shownEditor: ShownEditor;
declare var editorToolbar: EditorToolbar;

/** A place between two characters of a page. */
interface CharacterPlace {
    node: Text;
    offset: number;
}

// editor-place.ts
interface EditorPlace {
    characterAt(x: number, y: number): CharacterPlace | null;
    textBefore(block: HTMLElement, place: CharacterPlace): string;
    /** The place is as it is written in the attributes of the page. */
    fragmentOf(start: { line: string; column: string; lastLine?: string }, before: string): string;
}

interface EditorStartPosition {
    read(): StartPlace | null;
    goToInMonaco(editor: MonacoCodeEditor, position: StartPlace): void;
    goToInSimple(editor: SimpleEditor, position: StartPlace): void;
}

// ---- What the scripts offer each other ----

// site.ts
/** Chromium only, and not in TypeScript's own types yet: whether the page is loaded ahead, in case it is opened. */
interface Document {
    readonly prerendering?: boolean;
}

declare var setButtonDisabled: (button: HTMLElement, reason: string | null | undefined) => void;
declare var setButtonBusy: (button: HTMLElement, busy: boolean) => void;
declare var setButtonBusyUntilLeaving: (button: HTMLElement) => void;
declare var setSwitchBusy: (box: HTMLInputElement, busy: boolean) => void;
declare var showSettingsInUse: (button: HTMLElement, isInUse: boolean) => void;
declare var whileBusy: <T>(work: (cover: BusyCover) => Promise<T> | T, options?: BusyOptions) => Promise<T>;
declare var isBusy: () => boolean;
declare var decodeAddress: (address: string) => string;
declare var isAppAddress: (pathname: string) => boolean;
declare var onClickOf: (id: string, handler: () => void) => void;
declare var textsOf: (id: string) => Texts;
declare var fillIn: (text: string, values: Record<string, string | number>) => string;
declare var showStatus: (bar: HTMLElement, status: WorkStatus, detail?: Element | null) => void;
declare var formatSize: (bytes: number) => string;
declare var describeProgress: (status: WorkStatus | null | undefined) => string;
declare var describeStep: (status: WorkStatus | null | undefined) => string;

// _Operations.ts (only where someone is logged in)
declare var runningOperations: RunningOperations | undefined;
declare var entriesInWork: EntriesInWork | undefined;
/** Loads the listing again with the selection as it is (_SelectionBar.ts), after showing the message on the page it loads. */
declare var reloadKeepingSelection: ((message?: string, kind?: string) => void) | undefined;

/** How the text of a configuration editor is saved, as the page it is on has it (configEditor.beforeSaving). */
interface HowToSave {
    /** Not at all: what is shown as the answer to saving it (undefined: the server wasn't reached). */
    refusal?: Response;
    /** What is added to the address it is sent to. */
    query?: Record<string, string>;
    headers?: Record<string, string>;
    /** Whether a storage operation comes with it, which the page is covered with. */
    isOperation?: boolean;
}

/** ConfigEditorView.ts, for the page it is on. */
declare var configEditor: {
    /** Asked before the text of the editor is saved; null: it isn't to be saved. */
    beforeSaving?: () => Promise<HowToSave | null>;
};

/** field-names.ts: writes the former names of renamed fields into the definition of a list. */
interface FormerNames {
    /** Does it now, wherever the cursor is. */
    apply(): void;
    /** From now on, the names in the editor are those that count as the former ones: it was saved. */
    track(): void;
}
declare var keepFormerNames: (editor: MonacoCodeEditor) => FormerNames;

/** How a dialog is opened (dialogs.ts). */
interface OpenDialogOptions {
    /** What opens it: shows a spinner until the dialog is there. */
    button?: HTMLElement;
    /** What else the server is asked with, next to ?fragment=. */
    query?: Record<string, string>;
    /** The dialog itself, where the server sent it already as the answer to something else. */
    html?: string;
    /** Looks up what is in the dialog and attaches to it, before it is shown. */
    prepare?: (dialog: HTMLElement) => void;
}

/** Whether this page is shown in a peek over another one (peek.ts). */
declare var isInPeek: boolean;
/** Opens the page a link leads to in a peek, as Shift and a click on it does; in a peek, in place of what it shows. */
declare var openPeek: (link: HTMLAnchorElement) => void;
/**
 * In the editor of a markdown file: its text rendered by the server (as HTML), or translated by it to Markdown for elsewhere, where it has
 * changes that aren't saved, otherwise null. What isn't saved is
 * kept in the browser by then, so that an editor opened next starts with it.
 */
declare var renderUnsaved: ((as: 'render' | 'commonMark') => Promise<string> | null) | undefined;
/** In the editor of a file that was also edited in a peek over the page: loads the page again if the text is another there. Whether it does. */
declare var continueFromPeek: (() => boolean) | undefined;
/** What renderUnsaved gave, on its way to the page of the file that a peek opens next. */
declare var unsavedForPeek: { pathname: string; search: string; answer: Promise<string> } | undefined;
/** On that page, in the peek. */
declare var unsavedAnswer: Promise<string> | undefined;

/** Whether Escape would close the peek this page is shown in, as it does nothing else in it; only there. */
declare var wouldEscapeClosePeek: (() => boolean) | undefined;
/** Closes the peek this page is shown in; only there. */
declare var closePeek: (() => void) | undefined;

declare var openDialog: (name: string, options?: OpenDialogOptions) => Promise<HTMLElement | null>;

// live.ts: what the server tells the page as it happens
interface Live {
    /** The random id of the page, the same for all its connections. */
    pageId: string;
    /** The id of the tab the page is in, the same for each page the tab goes to. */
    tabId: string;
    /** The header that names the page, for a request of work that is kept while the page is open. */
    pageHeaders(): Record<string, string>;
    /** A new random id. */
    newId(): string;
    /** The header that gives the operation of a request its id, by which the page then finds it among those running. */
    operationHeaders(id: string): Record<string, string>;
    /** Runs the handler for each message of that name; the server sends what is current right after the page (re)connects. */
    on(message: string, handler: (data: unknown) => void): void;
    /** Runs the handler each time the page is connected (again), and now if it is. */
    onConnected(handler: () => void): void;
    /** Runs the handler each time the connection is lost. */
    onDisconnected(handler: () => void): void;
    isConnected(): boolean;
    /** Calls a method of the server's (LiveHub); throws while not connected, or if the connection is lost before it answers. */
    invoke<T = unknown>(method: string, ...args: unknown[]): Promise<T>;
    /** Whether the page has a live connection at all (only the pages of logged-in users do). */
    available: boolean;
    /** Ends the connection for good: it isn't made again (the tab was closed from another one). */
    stop(): void;
}

declare var live: Live;

// local-preferences.ts and page-options.ts
/** An option with what its value is checked by (PageSetting and AppliedSetting of the server). */
interface CheckedSetting {
    /** Dotted for a property of an option that is an object (downloadArchive.filetype). */
    name: string;
    default: unknown;
    type: string;
    choices: string[];
    min: number;
    max: number;
    step: number;
}

/** A block of options as it is written: inherit, then the options. */
type OptionsBlock = Record<string, unknown>;

/** One path of the local preferences, in the form of the entries of a user's preferences.json. */
interface LocalEntry {
    path: string;
    inherit?: boolean;
    options: OptionsBlock;
}

interface LocalPreferences {
    readonly STORAGE_KEY: string;
    read(): LocalEntry[];
    write(entries: LocalEntry[]): void;
    isSamePath(path: string, other: string): boolean;
    blockOf(path: string): OptionsBlock | null;
    takesValue(setting: CheckedSetting, value: unknown): boolean;
    valueOf(setting: CheckedSetting, paths: string[]): { value: unknown } | undefined;
    saveForAll(values: Record<string, unknown>): void;
    clear(): void;
}

interface PageOptions {
    readonly entryPath: string;
    value(name: string): unknown;
    disabledReason(name: string): string | null;
    localCounts(name: string): boolean;
    save(values: Record<string, unknown>): void;
    inferred(name: string): string | undefined;
    onInferredChange(name: string, listener: () => void): void;
}

declare var localPreferences: LocalPreferences;
declare var pageOptions: PageOptions;

// theme.ts
declare var getTheme: () => Theme;
declare var showTheme: (theme: Theme) => void;
declare var chooseTheme: (theme: Theme) => void;

// _Toasts.ts
interface NotifyOptions {
    /** Stays until it is clicked, instead of going away after a while. */
    sticky?: boolean;
    /** A link after the message, opened in a new tab. */
    link?: { text: string; href: string };
    /** A button after the message; clicking it dismisses the message and runs onClick. */
    action?: { text: string; onClick: () => void };
}
/** Shows a message; gives back what dismisses it (for a message that its page outdates). */
declare var notify: (message: string, kind?: string, options?: NotifyOptions) => () => void;
declare var notifyAfterNavigation: (message: string, kind?: string) => void;

// editor.ts
declare var editorZoom: EditorZoom;
declare var createEditor: (element: HTMLElement, options: CreateEditorOptions) => Promise<MonacoCodeEditor>;
declare var createDiffEditor: (element: HTMLElement, options: CreateDiffEditorOptions) => Promise<MonacoDiffEditor>;
/** What the selection (_SelectionBar.ts) gives the dragging over its rows (selection-drag.ts). */
interface SelectionDragOptions {
    rows: HTMLElement[];
    isBusy(): boolean;
    isChecked(row: HTMLElement): boolean;
    /** Not selected, but something inside it is. */
    isDashed(row: HTMLElement): boolean;
    unselectInside(row: HTMLElement): void;
    setRowChecked(row: HTMLElement, checked: boolean): void;
    renderHeaders(): void;
    /** Sends the change of the selection. */
    change(rows: HTMLElement[], select: boolean): void;
}

interface SelectionDrag {
    bind(options: SelectionDragOptions): void;
}

declare var selectionDrag: SelectionDrag;

// select-button.ts
type SelectButtonState = 'selected' | 'inside' | 'unselected';
declare var showSelectButton: (state: SelectButtonState, label: string) => void;

/** What the card of the selection offers to do with the pins of what is selected (PinOffer). */
interface PinOffer {
    /** Whether it unpins those that are pinned; otherwise it pins all of them. */
    unpins: boolean;
    forEveryone: boolean;
    /** Whether the configuration forces one of them, so that it can't be done. */
    forced: boolean;
    /** Whether only pins of redirects would change, which are for nobody in particular. */
    onlyRedirects: boolean;
    /** Why it can't be done for the user alone, or null if it can. */
    forMeDeniedReason: string | null;
}

/** A button with a menu, or without it where there is nothing to choose (_ChoiceButton.ts). */
interface ChoiceButton {
    /** Null hides it, with its shortcut. `disabledChoices` has why a choice of the menu can't be used, by its value (null: it can). */
    show(state: { label: string; hasMenu: boolean; disabledReason: string | null; disabledChoices?: Record<string, string | null> } | null): void;
    /** The one of its two buttons that is there. */
    shown(): HTMLElement;
    icons(): HTMLElement[];
    /** Called with the value that was chosen in the menu, or null without the menu. */
    onChosen(listener: (choice: string | null) => void): void;
}

declare var choiceButton: (id: string) => ChoiceButton;

/** Pinning the selection (_PinButton.ts), for the card of the selection (_SelectionBar.ts). */
interface SelectionPin {
    /** Null: there is nothing to pin here. */
    render(offer: PinOffer | null, disabledReason: string | null): void;
    bind(options: {
        /** The version of the selection, once the server has all changes of it. */
        version(): Promise<number>;
        /** Loads the listing again, with the selection as it is. */
        reload(message: string): void;
    }): void;
}

declare var selectionPin: SelectionPin;

/**
 * How far a view of a file is scrolled, as the line of its text at the top of the view, with the part of it scrolled past (12.5: halfway
 * through line 12, counted from 1), for file-scroll-memory.ts. Null while the view isn't shown.
 */
interface SourceScroller {
    readTopLine(): number | null;
    writeTopLine(line: number): void;
    onScroll(listener: () => void): void;
}

interface FileScrollMemory {
    /** Whether it went to where the file was left. */
    track(scroller: SourceScroller, restore: boolean): boolean;
}

declare var fileScrollMemory: FileScrollMemory;

interface SourceScrollers {
    ofMonaco(editor: MonacoCodeEditor, element: HTMLElement): SourceScroller;
    ofSimple(editor: SimpleEditor): SourceScroller;
    ofPreview(preview: HTMLElement): SourceScroller;
    coveredHeight(): number;
}

declare var sourceScrollers: SourceScrollers;

/** Back and forward through the places of the cursor of a code editor (editor-cursor-history.ts). */
interface EditorCursorHistory {
    bind(editor: MonacoCodeEditor): void;
}

/** Ctrl+G of a code editor, with lines counted from the cursor (editor-go-to-line.ts). */
interface EditorGoToLine {
    bind(editor: MonacoCodeEditor, texts: { goToLine: string; goToLineHint: string }): void;
}

/** The color of each user who edits a file live (user-colors.ts). */
interface UserColors {
    /** Gives the element the user's color (--remote-color) and a color for text on it (--remote-text). */
    set(element: HTMLElement, userId: string): void;
    selectionClass(userId: string): string;
}

interface RemotePerson {
    name: string;
    userId: string;
}

/** Where the cursors of a page are: anchor and head of each selection after each other, as offsets in the text. */
interface PageCursors {
    page: string;
    person: RemotePerson;
    places: number[];
}

/** The cursors of the other pages that edit a file live, in an editor (remote-cursors.ts, remote-cursors-simple.ts). */
interface RemoteCursorsView {
    show(cursors: PageCursors): void;
    keepOnly(pages: Set<string>): void;
    /** Where they are now. They are no longer drawn then. */
    takeAll(): PageCursors[];
}

declare var userColors: UserColors;
declare var remoteCursors: { bindToMonaco(editor: MonacoCodeEditor): RemoteCursorsView };
declare var simpleRemoteCursors: { bind(editor: SimpleEditor): RemoteCursorsView };
declare var editorCursorHistory: EditorCursorHistory;
declare var editorGoToLine: EditorGoToLine;
declare var textIndent: TextIndent;
declare var simpleEditor: SimpleEditor;
declare var markdownLists: MarkdownLists;
declare var editorPlace: EditorPlace;
declare var editorStartPosition: EditorStartPosition;

// The editor of the page (FileView.ts, ConfigEditorView.ts), which the tests look at too, and the one of the changes of a commit
declare var editor: MonacoCodeEditor | undefined;
declare var changesEditor: MonacoCodeEditor | MonacoDiffEditor | undefined;

// Pages of a file (FileView.ts, BinaryView.ts)
declare var saveFile: () => Promise<void>;
declare var toggleSimpleView: () => void;
declare var toggleAutoSave: () => void;
declare var indentSimpleView: (outdent: boolean) => void;
declare var toggleMediaFullscreen: () => void;
/** Asked by the rename (_RenameInput.ts) before it goes on: false stops it. */
declare var beforeRename: (() => boolean | undefined) | undefined;

// Markdown (markdown.ts, markdown-print.ts)
declare var markdownDiagramsRendered: Promise<void> | undefined;
/** Renders math, diagrams and abbreviations in the elements (markdown.ts), for blocks the live preview puts in (markdown-live.ts). */
declare var markdownSections: { addLinks(headings: HTMLElement[]): void; ofAddress(): HTMLElement | null; goTo(section: HTMLElement): void };
declare var markdownRendering: { render(elements: Element[]): Promise<void> };
declare var printMarkdown: () => Promise<void>;
/** The cards of entries (reference-cards.ts). */
declare var entryCards: { showBeside(link: HTMLAnchorElement, box: HTMLElement): void; close(): void };

// The history (_CommitSidebar.ts)
declare var toggleCommitSidebar: () => void;

// shortcuts.ts: whether the key event is one of the element's shortcuts
declare var matchesShortcutOf: (el: Element, e: KeyboardEvent) => boolean;
/** Shows or hides the shortcuts on the elements, as holding Right Ctrl does. */
declare var showKeyHints: (shown: boolean) => void;
/** Whether Escape would do something in this page now. */
/** As fetch, but the password of what one locks isn't asked for: the answer is the refusal (_PasswordModal.ts). */
declare var fetchWithoutAsking: typeof fetch;
declare var isEscapeTaken: () => boolean;

// Archives and passwords
declare var archiveDownload: ArchiveDownload;
declare var archiveUnzipping: ArchiveUnzipping;
declare var passwordPrompt: PasswordPrompt;

// Uploads
declare var uploadChunks: UploadChunks;
declare var uploadFiles: UploadFiles;
declare var uploadArchives: UploadArchives;
declare var ownFileChoices: OwnFileChoices;
declare var uploadList: UploadList;
declare var uploadQueue: UploadQueue;
declare var uploadOperation: UploadOperation | undefined;

// ---- Libraries that are loaded by the page, and not built here ----

interface BootstrapModal {
    show(): void;
    hide(): void;
    dispose(): void;
}

/** HTMX, on every page (_Head.cshtml): what the scripts use of it. */
declare var htmx: {
    /** Makes the hx- attributes in the element work, for one that HTMX didn't put there itself. */
    process(element: Element): void;
    trigger(element: Element, event: string): void;
};

declare var bootstrap: {
    Dropdown: { getOrCreateInstance(element: Element): { show(): void; hide(): void } };
    Modal: {
        getOrCreateInstance(element: Element): BootstrapModal;
        getInstance(element: Element): BootstrapModal | null;
    };
    Tooltip: {
        new (element: Element, options?: { trigger?: string }): unknown;
        getInstance(element: Element): { dispose(): void } | null;
    };
};

/** KaTeX, loaded only by a page that has math. */
declare var katex: {
    render(source: string, element: HTMLElement, options?: { displayMode?: boolean; throwOnError?: boolean }): void;
} | undefined;

/** SignalR's client, loaded only by the pages of logged-in users (for live.ts). */
declare var signalR: {
    HubConnectionBuilder: new () => SignalRConnectionBuilder;
    LogLevel: { Warning: number };
} | undefined;

interface SignalRConnectionBuilder {
    withUrl(url: string): SignalRConnectionBuilder;
    withAutomaticReconnect(policy: { nextRetryDelayInMilliseconds(context: { previousRetryCount: number }): number | null }): SignalRConnectionBuilder;
    configureLogging(level: number): SignalRConnectionBuilder;
    build(): SignalRConnection;
}

interface SignalRConnection {
    start(): Promise<void>;
    stop(): Promise<void>;
    on(message: string, handler: (data: unknown) => void): void;
    onclose(callback: (error?: Error) => void): void;
    onreconnecting(callback: (error?: Error) => void): void;
    onreconnected(callback: (connectionId?: string) => void): void;
    invoke<T = unknown>(method: string, ...args: unknown[]): Promise<T>;
}

/** Mermaid, loaded only by a page that has diagrams. */
declare var mermaid: {
    initialize(options: { startOnLoad?: boolean; securityLevel?: string; theme?: string }): void;
    render(id: string, source: string): Promise<{ svg: string }>;
} | undefined;
