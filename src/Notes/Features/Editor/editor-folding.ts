// Folding in the code editor, for every kind of text (what folds is up to its language, for Markdown see markdown-folding.ts):
//
//   editorFolding.bind(editor)        Alt+, folds or unfolds the innermost part the cursor is in
//   editorFolding.toggleAll(editor)   unfolds everything if anything is folded, and folds everything otherwise
(function () {
    window.editorFolding = {
        bind(editor) {
            editor.addCommand(monaco.KeyMod.Alt | monaco.KeyCode.Comma, () => editor.trigger('folding', 'editor.toggleFold', null));
        },
        async toggleAll(editor) {
            const model = await editor.getContribution<MonacoFoldingController>('editor.contrib.folding')?.getFoldingModel();
            if (!model)
                return;
            const { regions } = model;
            const isAnyFolded = Array.from({ length: regions.length }, (_, i) => regions.isCollapsed(i)).includes(true);
            editor.trigger('folding', isAnyFolded ? 'editor.unfoldAll' : 'editor.foldAll', null);
        }
    };
})();
