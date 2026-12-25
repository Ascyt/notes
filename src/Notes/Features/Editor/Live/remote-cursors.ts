// The cursors and selections of the other pages that edit a file live, drawn in the code editor (FileView.ts gives them, live-editing.ts
// gets them), each page's in its user's color (user-colors.ts). The name shows where a cursor is hovered (over a selection too) or while
// Right Ctrl is held (shortcuts.ts marks the page then). The simple editor has the same (remote-cursors-simple.ts).
//
//   const cursors = remoteCursors.bindToMonaco(editor);
//   cursors.show({ page, person: { name, userId }, places });   // anchor and head of each selection after each other, as offsets in the text
//   cursors.keepOnly(pages);                                    // the pages that still edit it
//   cursors.takeAll();                                          // where they are now, for the other editor: they are no longer drawn here
//
// What is drawn moves with the text (Monaco's decorations), until the page says where its cursors are next.
(function () {
    // A cursor: a thin line in the color, with the name above it
    class Caret implements MonacoContentWidget {
        readonly allowEditorOverflow = true;
        private readonly node: HTMLElement;

        constructor(private readonly editor: MonacoCodeEditor, private readonly id: string, private decoration: string, person: RemotePerson) {
            this.node = document.createElement('div');
            this.node.className = 'remote-caret';
            userColors.set(this.node, person.userId);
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
        person: RemotePerson;
        // Of each selection, one after the other: a decoration for its anchor and one for its head
        ends: string[];
        shades: string[];
        carets: Caret[];
    }

    // (Markdown, as Monaco shows a hover: a name is shown as written)
    const escapeMarkdown = (text: string) => text.replace(/[\\`*_{}[\]()#+\-.!<>|~]/g, '\\$&');

    let nextId = 0;

    function bindToMonaco(editor: MonacoCodeEditor): RemoteCursorsView {
        const drawn = new Map<string, Drawn>();

        function remove(page: string): void {
            const was = drawn.get(page);
            if (!was)
                return;
            for (const caret of was.carets)
                editor.removeContentWidget(caret);
            editor.deltaDecorations([...was.ends, ...was.shades], []);
            drawn.delete(page);
        }

        // The carets follow their decorations as the text changes
        editor.onDidChangeModelContent(() => {
            for (const { carets } of drawn.values())
                for (const caret of carets)
                    editor.layoutContentWidget(caret);
        });

        return {
            show({ page, person, places }) {
                remove(page);
                const model = editor.getModel();
                if (!model)
                    return;
                const stickiness = monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges;
                const rangeOf = (from: number, to: number) => {
                    const start = model.getPositionAt(from), end = model.getPositionAt(to);
                    return new monaco.Range(start.lineNumber, start.column, end.lineNumber, end.column);
                };
                const length = model.getValueLength();
                const within = places.map(place => Math.min(place, length));
                const shades: MonacoDecoration[] = [];
                for (let i = 0; i + 1 < within.length; i += 2) {
                    const [anchor, head] = [within[i], within[i + 1]];
                    if (anchor !== head)
                        shades.push({
                            range: rangeOf(Math.min(anchor, head), Math.max(anchor, head)),
                            options: {
                                className: userColors.selectionClass(person.userId), hoverMessage: { value: escapeMarkdown(person.name) }, stickiness
                            }
                        });
                }
                // (With nothing in them, to know where the places moved)
                const ends = editor.deltaDecorations([], within.map(place => ({ range: rangeOf(place, place), options: { stickiness } })));
                const carets = ends.filter((_, i) => i % 2 === 1).map(id => new Caret(editor, 'remote-caret-' + nextId++, id, person));
                for (const caret of carets)
                    editor.addContentWidget(caret);
                drawn.set(page, { person, ends, shades: editor.deltaDecorations([], shades), carets });
            },
            keepOnly(pages) {
                for (const page of [...drawn.keys()])
                    if (!pages.has(page))
                        remove(page);
            },
            takeAll() {
                const model = editor.getModel();
                const all = [...drawn].map(([page, { person, ends }]) => ({
                    page,
                    person,
                    places: ends.map(id => {
                        const range = model?.getDecorationRange(id);
                        return range ? model!.getOffsetAt({ lineNumber: range.startLineNumber, column: range.startColumn }) : 0;
                    })
                }));
                for (const page of [...drawn.keys()])
                    remove(page);
                return all;
            }
        };
    }

    window.remoteCursors = { bindToMonaco };
})();
