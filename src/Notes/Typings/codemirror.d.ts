// CodeMirror as the scripts have it: what is in Features/Editor/Simple/codemirror.bundle.mjs, with the types of its packages.

declare var CodeMirror:
    Pick<typeof import('@codemirror/state'), 'Annotation' | 'EditorSelection' | 'EditorState' | 'Prec' | 'StateEffect' | 'StateField' | 'Transaction'>
    & Pick<typeof import('@codemirror/view'), 'Decoration' | 'EditorView' | 'RectangleMarker' | 'keymap' | 'layer'>
    & Pick<typeof import('@codemirror/commands'), 'history' | 'insertNewline' | 'isolateHistory' | 'redo' | 'standardKeymap' | 'undo'>;

type CodeMirrorView = import('@codemirror/view').EditorView;
type CodeMirrorUpdate = import('@codemirror/view').ViewUpdate;
type CodeMirrorKey = import('@codemirror/view').KeyBinding;
type CodeMirrorDecorations = import('@codemirror/view').DecorationSet;
type CodeMirrorText = import('@codemirror/state').Text;
