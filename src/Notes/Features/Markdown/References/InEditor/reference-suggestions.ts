// Suggests how a reference goes on while it is typed in the code editor (docs/usage/references.md, Suggestions). What there is depends on what the
// user may see, so the server is asked: once when the list opens, which Monaco then narrows itself while more is typed.
//
//   referenceSuggestions.bind(editor)     for whoever may change the file
(function () {
    const TRIGGERS = ['@', '/', '#', '$', ':'];

    // What is before the cursor, from the last whitespace on, or from the bracket that the reference is in
    function writtenBefore(line: string): string {
        const word = /\S*$/.exec(line)![0];
        return word.slice(Math.max(0, word.lastIndexOf('<'), word.lastIndexOf('](')));
    }

    // Whether a character that was typed may go on with a reference. Most don't ("and/or", "https://", "phone::", "## "), and needn't be asked about.
    function mayGoOn(written: string, typed: string): boolean {
        const text = written.replace(/^(?:<|\]\()/, '');
        switch (typed) {
            case '/': return /^\.{0,2}\/(?!\/)/.test(text);
            case '#': return !text.startsWith('##');
            case ':': return text.length > 1 && !text.endsWith('::');
            default: return true;
        }
    }

    async function askServer(written: string, signal: AbortSignal): Promise<{ suggestions: ReferenceSuggestion[]; isIncomplete: boolean } | null> {
        try {
            const token = document.querySelector<HTMLInputElement>('input[name="__RequestVerificationToken"]')!.value;
            const response = await fetch('?suggestions', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token, 'Content-Type': 'text/plain; charset=utf-8' },
                body: written,
                signal
            });
            return response.ok ? await response.json() : null;
        } catch (e) {
            if (!signal.aborted)
                console.error(e);
            return null;
        }
    }

    function isInBlock(model: MonacoModel, position: MonacoPosition): boolean {
        const before = model.getValueInRange(new monaco.Range(1, 1, position.lineNumber, position.column)).replace(/\r\n?/g, '\n');
        return markdownStructure.blockAt(model.getValue(1).replace(/\r\n?/g, '\n'), before.length) !== null;
    }

    // What is looked for with what is typed. The name also without what it starts with ("john" finds @john), and the title of an entry.
    function searchedTextOf({ text, kind, detail }: ReferenceSuggestion): string {
        const isEntry = kind === 'Keyword' || kind === 'Directory' || kind === 'File';
        return isEntry ? `${text} ${text.replace(/^[^\p{L}\p{N}]+/u, '')} ${detail ?? ''}` : text;
    }

    window.referenceSuggestions = {
        bind(editor) {
            // Enter still starts a new line after "Ask @john:", as nothing is selected when the list opens after one of the characters, and after
            // "Ask @john", where what is selected is there already
            editor.updateOptions({ suggest: { selectionMode: 'whenQuickSuggestion' }, acceptSuggestionOnEnter: 'smart' });

            const kinds = monaco.languages.CompletionItemKind;
            const icons: Record<ReferenceSuggestion['kind'], number> = {
                Keyword: kinds.Reference, Directory: kinds.Folder, File: kinds.File, Section: kinds.Field, Variable: kinds.Variable, Type: kinds.EnumMember
            };
            monaco.languages.registerCompletionItemProvider('markdown', {
                triggerCharacters: TRIGGERS,
                async provideCompletionItems(model, position, context, cancelled) {
                    const written = writtenBefore(model.getLineContent(position.lineNumber).slice(0, position.column - 1));
                    if (model !== editor.getModel() || (context.triggerCharacter && !mayGoOn(written, context.triggerCharacter)) || isInBlock(model, position))
                        return null;

                    // (A # at the start of a line is mostly that of a heading: nothing opens by itself there)
                    if (context.triggerCharacter === '#' && written === '#' && position.column === 2)
                        return null;

                    const asking = new AbortController();
                    cancelled.onCancellationRequested(() => asking.abort());
                    const found = await askServer(written, asking.signal);
                    if (!found)
                        return null;
                    const start = position.column - written.length;
                    return {
                        incomplete: found.isIncomplete,
                        suggestions: found.suggestions.map((suggestion, i) => ({
                            label: { label: suggestion.text, description: suggestion.detail ?? undefined },
                            kind: icons[suggestion.kind],
                            insertText: suggestion.text,
                            range: new monaco.Range(position.lineNumber, start + suggestion.start, position.lineNumber, position.column),
                            filterText: searchedTextOf(suggestion),
                            sortText: String(i).padStart(5, '0'),
                            // (On with what is in it)
                            command: suggestion.kind === 'Directory' ? { id: 'editor.action.triggerSuggest', title: '' } : undefined
                        }))
                    };
                }
            });
        }
    };
})();
