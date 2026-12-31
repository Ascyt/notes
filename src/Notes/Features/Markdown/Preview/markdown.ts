// Renders what the server leaves to the browser in the preview of a markdown file (see MarkdownRenderer): math with KaTeX,
// mermaid code blocks as diagrams, what abbreviations stand for, and the links to sections (markdown-sections.ts). The page loads KaTeX and
// mermaid if the file has math or diagrams, and this script after them. Blocks that the live preview puts in later (markdown-live.ts) are rendered the same way:
//
//   markdownRendering.render(elements)   renders what is in the elements (loading KaTeX or mermaid first if the page doesn't have it yet)
(function () {
    // The file, or the table of a list with values from its items. (None on a page that only has cards, reference-cards.ts)
    const preview = document.querySelector<HTMLElement>('[data-rendered-markdown]');
    const texts = textsOf('markdown-texts');

    // KaTeX and mermaid, for a page that didn't load them (math or diagrams came in later): from where the page says they are
    const libraries = () => document.querySelector<HTMLElement>('[data-katex-script]')?.dataset;
    const loading = new Map<string, Promise<void>>();
    function load(url: string | undefined, isStyle = false): Promise<void> {
        if (!url)
            return Promise.reject(new Error('Not known where to load it from.'));
        let loaded = loading.get(url);
        if (!loaded) {
            loaded = new Promise<void>(function (resolve, reject) {
                const element = isStyle ? Object.assign(document.createElement('link'), { rel: 'stylesheet', href: url })
                    : Object.assign(document.createElement('script'), { src: url });
                element.addEventListener('load', () => resolve());
                element.addEventListener('error', () => reject(new Error('Could not load ' + url)));
                document.head.append(element);
            });
            loading.set(url, loaded);
        }
        return loaded;
    }

    const all = <T extends Element>(elements: Element[], selector: string): T[] =>
        elements.flatMap(element => [...(element.matches(selector) ? [element as T] : []), ...element.querySelectorAll<T>(selector)]);

    // ---- Abbreviations ----

    // The browser shows the title of an <abbr> only on hover, which phones don't have. A tooltip that also opens when the abbreviation
    // has the focus works there (tapping focuses it, tapping elsewhere closes it) and with the keyboard.
    function renderAbbreviations(elements: Element[]): void {
        for (const abbreviation of all<HTMLElement>(elements, 'abbr[title]')) {
            abbreviation.tabIndex = 0;
            new bootstrap.Tooltip(abbreviation, { trigger: 'hover focus' });
            abbreviation.addEventListener('click', () => abbreviation.focus()); // not every phone browser focuses it on a tap by itself
        }
    }

    // ...nor takes the focus away when tapping somewhere that can't have it
    document.addEventListener('click', function (e) {
        if (document.activeElement instanceof HTMLElement && document.activeElement.matches('[data-rendered-markdown] abbr')
            && !document.activeElement.contains(e.target as Node))
            document.activeElement.blur();
    });

    // ---- Math ----

    // Markdig writes inline math as <span class="math">\(...\)</span> and display math as <div class="math">\[...\]</div>
    async function renderMath(elements: Element[]): Promise<void> {
        const formulas = all<HTMLElement>(elements, '.math');
        if (formulas.length === 0)
            return;
        if (!window.katex)
            await Promise.all([load(libraries()?.katexStyle, true), load(libraries()?.katexScript)]);
        for (const element of formulas) {
            const isDisplay = element.tagName === 'DIV';
            const source = element.textContent!.trim().replace(/^\\[([]/, '').replace(/\\[)\]]$/, '');
            // An error is shown in place of the formula (in red), instead of stopping the rest
            window.katex!.render(source, element, { displayMode: isDisplay, throwOnError: false });
        }
    }

    // ---- Diagrams ----

    interface Diagram { container: HTMLElement; block: Element; source: string }
    const diagrams: Diagram[] = [];
    let renderCount = 0;

    async function renderDiagram(diagram: Diagram): Promise<void> {
        const id = 'markdown-diagram-' + renderCount++;
        try {
            const { svg } = await window.mermaid!.render(id, diagram.source);
            diagram.container.innerHTML = svg;
        } catch (error) {
            // The text as it was, and why it isn't a diagram
            document.getElementById('d' + id)?.remove(); // what mermaid leaves behind of a failed attempt
            const message = document.createElement('div');
            message.className = 'small text-danger';
            message.dataset.diagramError = '';
            message.textContent = fillIn(texts.diagramNotDrawn, { error: error instanceof Error && error.message ? error.message : String(error) });
            diagram.container.replaceChildren(diagram.block, message);
        }
    }

    // Strict: mermaid cleans what the diagram contains, and doesn't allow scripts or clicks in it. Its colors are those of the theme.
    function initializeMermaid(): void {
        window.mermaid!.initialize({ startOnLoad: false, securityLevel: 'strict', theme: getTheme() === 'light' ? 'default' : 'dark' });
    }

    async function renderDiagrams(elements: Element[]): Promise<void> {
        // The text of each block, read from the escaped code block, so nothing of it ever becomes markup on its own
        const added = all(elements, 'pre > code.language-mermaid').map(function (code) {
            const container = document.createElement('div');
            container.className = 'markdown-diagram';
            const block = code.parentElement!;
            block.replaceWith(container);
            return { container, block, source: code.textContent ?? '' };
        });
        if (added.length === 0)
            return;
        if (!window.mermaid)
            await load(libraries()?.mermaidScript);
        if (diagrams.length === 0)
            initializeMermaid();
        diagrams.push(...added);
        for (const diagram of added)
            await renderDiagram(diagram);
    }

    // Again whenever the theme changes, as mermaid bakes its colors into the picture (those the live preview took out are forgotten)
    async function renderAllDiagrams(): Promise<void> {
        diagrams.splice(0, diagrams.length, ...diagrams.filter(diagram => diagram.container.isConnected));
        initializeMermaid();
        for (const diagram of diagrams)
            await renderDiagram(diagram);
    }
    window.addEventListener('themechange', function () {
        if (diagrams.length > 0)
            window.markdownDiagramsRendered = renderAllDiagrams();
    });

    // ---- All of it ----

    function render(elements: Element[]): Promise<void> {
        markdownSections.addLinks(all<HTMLElement>(elements, 'h1, h2, h3, h4, h5, h6, .markdown-fields > dt'));
        // (Bootstrap's script comes at the end of the page, after this one)
        if (typeof bootstrap === 'undefined')
            document.addEventListener('DOMContentLoaded', () => renderAbbreviations(elements), { once: true });
        else
            renderAbbreviations(elements);
        // Kept, so that printing (markdown-print.ts) can wait for the diagrams in the colors of the theme it prints in
        const diagramsRendered = renderDiagrams(elements);
        if (all(elements, '.markdown-diagram').length > 0)
            window.markdownDiagramsRendered = diagramsRendered;
        return Promise.all([renderMath(elements), diagramsRendered]).then(() => undefined, error => console.error(error));
    }

    window.markdownRendering = { render };
    void render([...preview?.children ?? []]);
})();
