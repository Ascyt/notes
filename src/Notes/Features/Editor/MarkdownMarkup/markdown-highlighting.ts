// What the Markdown of the code editor doesn't have gets the colors of what it has: items of a list that counts by itself (". "), which it would
// show as code further in, and the name and the "::" of a field.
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
            // (Monaco sets its own once it needs it, which would take the place of this one: so it has to need it first)
            await monaco.editor.colorize('', 'markdown', {});
            // (It goes line by line, so what looks like a field in a box is colored too)
            const root = [
                [/^\s*\.\s/, 'keyword'],
                [/^[A-Za-z\u00aa-\uffff][\w\u00aa-\uffff-]{0,63}::(?=[ \t]|$)/, 'keyword'],
                [/^::[ \t]*$/, 'keyword'],
                ...language.tokenizer.root
            ];
            monaco.languages.setMonarchTokensProvider('markdown', { ...language, tokenizer: { ...language.tokenizer, root } });
        }
    };
})();
