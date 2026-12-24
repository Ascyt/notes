// The row of icons above the editor of a file (_EditorToolbar.cshtml): the markup of Markdown, for whichever editor is shown, and the help. What
// the markup is and how it is switched on and off is in MarkdownMarkup/; this connects it with the buttons ([data-markdown-tool]), which are green
// while the cursor is in what they write. The other buttons of the row belong to the page (FileView.ts) and the zoom (editor.ts).
//
//   editorToolbar.bindToMonaco(editor)   follows the cursor of the code editor, once it is there
//   editorToolbar.update()               for the page, when it shows the other editor
(function () {
    const MARKS = ['bold', 'italic', 'underline', 'strikethrough', 'highlight', 'code', 'subscript', 'superscript'];
    const LINE_KINDS = /^(?:heading-\d|numbered-list|bullet-list|task-list|quote|code-block)$/;

    const texts = textsOf('editor-toolbar-texts');
    const toolbar = document.getElementById('editor-toolbar')!;
    const simpleElement = document.getElementById('simple-editor')!;
    const toolButtons = [...toolbar.querySelectorAll<HTMLElement>('[data-markdown-tool]')];
    const menuButtons = [...toolbar.querySelectorAll<HTMLElement>('.toolbar-menu-button')];

    // The editor keeps the focus, and a phone its keyboard
    toolbar.addEventListener('mousedown', e => e.preventDefault());

    // ---- Writing the markup ----

    function use(tool: string): void {
        const shown = shownEditor.read();
        if (!shown)
            return;
        const { text, selection } = shown;
        shownEditor.apply(MARKS.includes(tool) ? markdownMarks.toggle(text, selection, tool as MarkdownMark)
            : LINE_KINDS.test(tool) ? markdownLines.toggle(text, selection, tool as MarkdownLineKind)
            : tool === 'link' ? markdownInsert.link(text, selection)
            : markdownInsert.insert(text, selection, tool as MarkdownInsertion));
    }

    // Something else is typed in (the name of the file), which the shortcuts of the editor aren't for
    function isTypingElsewhere(): boolean {
        const focused = document.activeElement;
        return focused !== null && focused.matches('input, textarea, select') && focused !== simpleElement && !focused.closest('.monaco-editor');
    }

    for (const button of toolButtons) {
        button.addEventListener('click', () => use(button.dataset.markdownTool!));
        button.addEventListener('shortcut', function (e) {
            if (isTypingElsewhere())
                e.preventDefault();
        });
    }

    // ---- The menus, with the keyboard ----

    const itemsOf = (menuButton: HTMLElement) => toolButtons.filter(button => menuButton.parentElement!.contains(button));

    // With the focus in it, from where Bootstrap has the arrow keys
    function openMenu(menuButton: HTMLElement, item: HTMLElement): void {
        bootstrap.Dropdown.getOrCreateInstance(menuButton).show();
        item.focus();
    }

    // A heading stops being one. Elsewhere the menu opens at the level of the section the cursor is in.
    function useHeadingShortcut(menuButton: HTMLElement): void {
        const shown = shownEditor.read();
        if (!shown)
            return;
        const { text, selection } = shown;
        const current = [...markdownLines.activeAt(text, selection)].find(kind => kind.startsWith('heading-'));
        if (current) {
            use(current);
            return;
        }
        const line = text.slice(0, selection.start).split('\n').length - 1;
        const level = markdownStructure.outlineOf(text).headings.filter(heading => heading.line <= line).at(-1)?.level ?? 1;
        openMenu(menuButton, itemsOf(menuButton).find(item => item.dataset.markdownTool === `heading-${level}`)!);
    }

    for (const menuButton of menuButtons) {
        menuButton.addEventListener('shortcut', function (e) {
            e.preventDefault();
            if (isTypingElsewhere())
                return;
            if (menuButton.id === 'headings-menu-button')
                useHeadingShortcut(menuButton);
            else
                openMenu(menuButton, itemsOf(menuButton).find(item => item.getAttribute('aria-disabled') !== 'true')!);
        });
    }

    // The shortcut of a button that is disabled where the cursor is does nothing, rather than what the browser or the code editor has it for.
    // (On the window, so that it comes before shortcuts.ts, which goes by whether the button is disabled: that has to be up to date)
    window.addEventListener('keydown', function (e) {
        if (!(e.target instanceof Element && e.target.closest('#editor, #simple-editor, #editor-toolbar')))
            return;
        // Escape in a menu leads back to the text, where Bootstrap would lead to the menu's button
        const openMenuButton = menuButtons.find(button => button.classList.contains('show'));
        if (e.key === 'Escape' && openMenuButton) {
            e.preventDefault();
            e.stopPropagation();
            bootstrap.Dropdown.getOrCreateInstance(openMenuButton).hide();
            shownEditor.focus();
            return;
        }
        if (isUpdating)
            showWhereTheCursorIs();
        // (While writing, the headings have their shortcut before the page's menu, where it leads to Hangfire)
        const menuButton = menuButtons.find(button => matchesShortcutOf(button, e));
        if (menuButton) {
            e.preventDefault();
            e.stopPropagation();
            if (!e.repeat && menuButton.getAttribute('aria-disabled') !== 'true')
                menuButton.dispatchEvent(new CustomEvent('shortcut', { cancelable: true }));
        } else if (toolButtons.some(button => button.getAttribute('aria-disabled') === 'true' && matchesShortcutOf(button, e))) {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);

    // ---- What the cursor is in ----

    // Why a tool can't be used there, or null
    function disabledReason(tool: string, block: MarkdownBlock | null, active: Set<string>): string | null {
        if (block)
            return tool === 'code-block' && block.kind === 'code' ? null : block.kind === 'code' ? texts.notInCode : texts.notInMath;
        // In a line of text with code or math in it, the line can still become something else
        if (LINE_KINDS.test(tool) || tool === 'code')
            return tool === 'code' && active.has('math') ? texts.notInMath : null;
        return active.has('code') ? texts.notInCode : active.has('math') ? texts.notInMath : null;
    }

    function show(button: HTMLElement, isActive: boolean, reason: string | null): void {
        if (button.getAttribute('aria-pressed') !== String(isActive)) {
            button.setAttribute('aria-pressed', String(isActive));
            button.classList.toggle('text-success', isActive);
            button.classList.toggle('text-body', !isActive);
        }
        if ((button.dataset.disabledReason || null) !== reason)
            setButtonDisabled(button, reason);
    }

    function showWhereTheCursorIs(): void {
        const shown = shownEditor.read();
        if (!shown)
            return;
        const { text, selection } = shown;
        const startBlock = markdownStructure.blockAt(text, selection.start);
        const block = startBlock && selection.end <= startBlock.to ? startBlock : null;
        const active = new Set<string>([...block ? [] : markdownMarks.activeAt(text, selection), ...markdownLines.activeAt(text, selection)]);
        for (const button of toolButtons) {
            const tool = button.dataset.markdownTool!;
            // (Math is written by the Insert menu, but not switched off by it)
            show(button, tool !== 'math' && active.has(tool), disabledReason(tool, block, active));
        }
        // A menu is what its items are
        for (const menuButton of menuButtons) {
            const items = itemsOf(menuButton);
            show(menuButton, items.some(item => item.getAttribute('aria-pressed') === 'true'),
                items.every(item => item.dataset.disabledReason) ? items[0].dataset.disabledReason! : null);
        }
    }

    // Once per frame at most, however often the cursor moves in it
    let isUpdating = false;
    function update(): void {
        if (isUpdating || toolButtons.length === 0)
            return;
        isUpdating = true;
        requestAnimationFrame(function () {
            isUpdating = false;
            showWhereTheCursorIs();
        });
    }

    simpleElement.addEventListener('input', update);
    document.addEventListener('selectionchange', function () {
        if (document.activeElement === simpleElement)
            update();
    });

    // ---- The help ----

    onClickOf('editor-help-button', async function () {
        const dialog = await openDialog('editor-help', {
            button: document.getElementById('editor-help-button')!,
            query: { editor: shownEditor.isSimple() ? 'simple' : 'code' }
        });
        dialog?.addEventListener('hidden.bs.modal', () => shownEditor.focus());
    });

    window.editorToolbar = {
        update,
        bindToMonaco(editor) {
            editor.onDidChangeCursorSelection(update);
            editor.onDidChangeModelContent(update);
        }
    };
})();
