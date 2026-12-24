// Items of a list that counts by itself (". ") get the color of other lists in the code editor, whose Markdown doesn't have them: further in, it
// would show them as code.
//
//   markdownHighlighting.register()   for all Markdown the code editor shows
(function () {
    window.markdownHighlighting = {
        async register() {
            // (Monaco loads what it knows of a language when it is first shown; without it, the text only keeps the colors it has)
            const markdown = await monaco.languages.getLanguages().find(language => language.id === 'markdown')?.loader?.();
            if (!markdown)
                return;
            const { language } = markdown;
            const root = [[/^\s*\.\s/, 'keyword'], ...language.tokenizer.root];
            monaco.languages.setMonarchTokensProvider('markdown', { ...language, tokenizer: { ...language.tokenizer, root } });
        }
    };
})();
