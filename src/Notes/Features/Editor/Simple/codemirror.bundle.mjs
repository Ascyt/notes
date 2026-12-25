// What of CodeMirror the simple editor uses, as window.CodeMirror (build-bundles.mjs makes codemirror.js of this). The types of it are in
// Typings/codemirror.d.ts.
export { Annotation, EditorSelection, EditorState, Prec, StateEffect, StateField, Transaction } from '@codemirror/state';
export { Decoration, EditorView, RectangleMarker, keymap, layer } from '@codemirror/view';
export { history, insertNewline, isolateHistory, redo, standardKeymap, undo } from '@codemirror/commands';
