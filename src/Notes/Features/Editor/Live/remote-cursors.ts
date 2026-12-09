// The cursors and selections of the other pages that edit a file live, drawn in the code editor (FileView.ts gives them, live-editing.ts
// gets them). Each page's are in its user's color: full saturation and value, the hue worked out from the user's id, so a user always has the
// same one. The name shows where a cursor is hovered (over a selection too) or while Right Ctrl is held (shortcuts.ts marks the page then).
//
//   const cursors = remoteCursors.bind(editor);
//   cursors.show(page, { name, userId }, places);   // anchor and head of each selection after each other, as offsets in the text
//   cursors.keepOnly(pages);                        // the pages that still edit it
//   cursors.clear();
//
// What is drawn moves with the text (Monaco's decorations), until the page says where its cursors are next.
(function () {
    interface Person {
        name: string;
        userId: string;
    }

    // A cursor: a thin line in the color, with the name above it
    class Caret implements MonacoContentWidget {
        readonly allowEditorOverflow = true;
        private readonly node: HTMLElement;

        constructor(private readonly editor: MonacoCodeEditor, private readonly id: string, private decoration: string, person: Person) {
            this.node = document.createElement('div');
            this.node.className = 'remote-caret';
            setColor(this.node, person.userId);
            this.node.style.height = Number(editor.getOption(monaco.editor.EditorOption.lineHeight)) + 'px';
            const name = document.createElement('div');
            name.className = 'remote-caret-name';
            name.textContent = person.name;
            this.node.appendChild(name);
        }

        getId(): string {
            return this.id;
        }

        getDomNode(): HTMLElement {
            return this.node;
        }

        // Where its decoration has moved to with the text
        getPosition(): { position: MonacoPosition; preference: number[] } | null {
            const range = this.editor.getModel()?.getDecorationRange(this.decoration);
            return range
                ? { position: { lineNumber: range.startLineNumber, column: range.startColumn }, preference: [monaco.editor.ContentWidgetPositionPreference.EXACT] }
                : null;
        }
    }

    interface Drawn {
        decorations: string[];
        carets: Caret[];
    }

    function hueOf(userId: string): number {
        return TextOperation.hash(userId) % 360;
    }

    // The color, and black or white for text on it, whichever can be read (the blues and purples are dark at full value)
    function setColor(element: HTMLElement, userId: string): void {
        const hue = hueOf(userId);
        element.style.setProperty('--remote-color', `hsl(${hue} 100% 50%)`);
        element.style.setProperty('--remote-text', isDark(hue) ? '#fff' : '#000');
    }

    // Relative luminance (WCAG) of the color of full saturation and value with the hue
    function isDark(hue: number): boolean {
        const channel = (n: number) => {
            const k = (n + hue / 60) % 6;
            const value = 1 - Math.max(0, Math.min(k, 4 - k, 1));
            return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
        };
        const luminance = 0.2126 * channel(5) + 0.7152 * channel(3) + 0.0722 * channel(1);
        return luminance < 0.18;
    }

    // A selection's class has to be one of its own for its color (decorations take classes only): one rule per hue, made when first needed
    const madeHues = new Set<number>();
    let styleSheet: HTMLStyleElement | null = null;
    function selectionClassOf(userId: string): string {
        const hue = hueOf(userId);
        if (!madeHues.has(hue)) {
            madeHues.add(hue);
            styleSheet ??= document.head.appendChild(document.createElement('style'));
            styleSheet.append(`.remote-selection-${hue} { background-color: hsl(${hue} 100% 50% / 0.25); }\n`);
        }
        return `remote-selection remote-selection-${hue}`;
    }

    // (Markdown, as Monaco shows a hover: a name is shown as written)
    const escapeMarkdown = (text: string) => text.replace(/[\\`*_{}[\]()#+\-.!<>|~]/g, '\\$&');

    let nextId = 0;

    window.remoteCursors = {
        bind(editor) {
            const drawn = new Map<string, Drawn>();

            function remove(page: string): void {
                const was = drawn.get(page);
                if (!was)
                    return;
                for (const caret of was.carets)
                    editor.removeContentWidget(caret);
                editor.deltaDecorations(was.decorations, []);
                drawn.delete(page);
            }

            // The carets follow their decorations as the text changes
            editor.onDidChangeModelContent(() => {
                for (const { carets } of drawn.values())
                    for (const caret of carets)
                        editor.layoutContentWidget(caret);
            });

            return {
                show(page, person, places) {
                    remove(page);
                    const model = editor.getModel();
                    if (!model)
                        return;
                    const length = model.getValueLength();
                    const decorations: MonacoDecoration[] = [];
                    const heads: number[] = [];
                    for (let i = 0; i + 1 < places.length; i += 2) {
                        const anchor = Math.min(places[i], length);
                        const head = Math.min(places[i + 1], length);
                        heads.push(head);
                        if (anchor !== head) {
                            const start = model.getPositionAt(Math.min(anchor, head));
                            const end = model.getPositionAt(Math.max(anchor, head));
                            decorations.push({
                                range: new monaco.Range(start.lineNumber, start.column, end.lineNumber, end.column),
                                options: {
                                    className: selectionClassOf(person.userId),
                                    hoverMessage: { value: escapeMarkdown(person.name) },
                                    stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges
                                }
                            });
                        }
                    }
                    // (Each caret has a decoration of its own, with nothing in it, to know where it moved)
                    const caretDecorations = heads.map(head => {
                        const at = model.getPositionAt(head);
                        return {
                            range: new monaco.Range(at.lineNumber, at.column, at.lineNumber, at.column),
                            options: { stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges }
                        };
                    });
                    const ids = editor.deltaDecorations([], [...decorations, ...caretDecorations]);
                    const carets = ids.slice(decorations.length).map(id => new Caret(editor, 'remote-caret-' + nextId++, id, person));
                    for (const caret of carets)
                        editor.addContentWidget(caret);
                    drawn.set(page, { decorations: ids, carets });
                },
                keepOnly(pages) {
                    for (const page of [...drawn.keys()])
                        if (!pages.has(page))
                            remove(page);
                },
                clear() {
                    for (const page of [...drawn.keys()])
                        remove(page);
                }
            };
        },
        setColor
    };
})();
