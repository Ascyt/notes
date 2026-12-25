// The cursors and selections of the other pages that edit a file live, drawn in the simple editor as remote-cursors.ts draws them in the
// code editor.
//
//   const cursors = simpleRemoteCursors.bind(simpleEditor);     // the same as remoteCursors.bindToMonaco gives
//
// They are drawn in layers over and under the text, not in it: a change of the text's elements would disturb a phone's keyboard while a word
// is being written. The name shows while the mouse is near a cursor or after a tap on it, or while Right Ctrl is held.
(function () {
    const { EditorSelection, RectangleMarker, StateEffect, StateField, layer } = CodeMirror;

    const HOVER_PX = 4; // how far from the line it is still hovered

    // A cursor: a thin line in the color, with the name above it (below in the first line, and to the left near the right side, where there is
    // no room)
    class CaretMarker {
        constructor(private readonly person: RemotePerson, private readonly left: number, private readonly top: number,
            private readonly height: number, private readonly nameClass: string) { }

        eq(other: CaretMarker): boolean {
            return other.person === this.person && other.left === this.left && other.top === this.top && other.height === this.height
                && other.nameClass === this.nameClass;
        }

        draw(): HTMLElement {
            const caret = document.createElement('div');
            caret.className = 'remote-caret';
            userColors.set(caret, this.person.userId);
            caret.style.left = this.left + 'px';
            caret.style.top = this.top + 'px';
            caret.style.height = this.height + 'px';
            const name = document.createElement('div');
            name.className = 'remote-caret-name' + this.nameClass;
            name.textContent = this.person.name;
            caret.appendChild(name);
            return caret;
        }
    }

    function bind(editor: SimpleEditor): RemoteCursorsView {
        const { view } = editor;

        // What is drawn moves with the text, until the page says where its cursors are next
        const setAll = StateEffect.define<PageCursors[]>();
        const shown = StateField.define<PageCursors[]>({
            create: () => [],
            update(all, transaction) {
                if (transaction.docChanged && all.length > 0)
                    // (Text put in where a cursor is comes before it, as on the server)
                    all = all.map(cursors => ({ ...cursors, places: cursors.places.map(place => transaction.changes.mapPos(place, 1)) }));
                for (const effect of transaction.effects)
                    if (effect.is(setAll))
                        all = effect.value;
                return all;
            }
        });

        function caretsOf({ person, places }: PageCursors): CaretMarker[] {
            return places.filter((_, i) => i % 2 === 1).flatMap(head =>
                RectangleMarker.forRange(view, '', EditorSelection.cursor(head)).map(({ left, top, height }) => new CaretMarker(person, left, top, height,
                    (top < height ? ' remote-caret-name-below' : '') + (left > view.scrollDOM.clientWidth / 2 ? ' remote-caret-name-left' : ''))));
        }

        function shadesOf({ person, places }: PageCursors): InstanceType<typeof RectangleMarker>[] {
            return places.flatMap((head, i) => i % 2 === 0 || places[i - 1] === head
                ? []
                : RectangleMarker.forRange(view, userColors.selectionClass(person.userId), EditorSelection.range(places[i - 1], head)));
        }

        const drawnAgain = (update: CodeMirrorUpdate) => update.startState.field(shown) !== update.state.field(shown);
        const layerClass = 'remote-cursors-layer';
        view.dispatch({
            effects: StateEffect.appendConfig.of([
                shown,
                layer({ above: true, class: layerClass, update: drawnAgain, markers: () => view.state.field(shown).flatMap(caretsOf) }),
                layer({ above: false, class: layerClass, update: drawnAgain, markers: () => view.state.field(shown).flatMap(shadesOf) })
            ])
        });

        // The layers let the mouse through, so that a click next to a cursor goes to the text
        function markHovered(isHovered: (caret: DOMRect) => boolean): void {
            for (const caret of view.dom.querySelectorAll('.remote-caret'))
                caret.classList.toggle('remote-caret-hovered', isHovered(caret.getBoundingClientRect()));
        }
        view.dom.addEventListener('mousemove', e => markHovered(caret => e.clientX >= caret.left - HOVER_PX && e.clientX <= caret.right + HOVER_PX
            && e.clientY >= caret.top && e.clientY <= caret.bottom));
        view.dom.addEventListener('mouseleave', () => markHovered(() => false));

        const all = () => view.state.field(shown);
        const set = (cursors: PageCursors[]) => view.dispatch({ effects: setAll.of(cursors) });
        return {
            show(cursors) {
                const length = view.state.doc.length;
                set([...all().filter(other => other.page !== cursors.page),
                    { ...cursors, places: cursors.places.map(place => Math.min(place, length)) }]);
            },
            keepOnly(pages) {
                if (all().some(cursors => !pages.has(cursors.page)))
                    set(all().filter(cursors => pages.has(cursors.page)));
            },
            takeAll() {
                const taken = all();
                if (taken.length > 0)
                    set([]);
                return taken;
            }
        };
    }

    window.simpleRemoteCursors = { bind };
})();
