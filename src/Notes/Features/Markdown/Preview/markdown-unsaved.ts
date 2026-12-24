// The peek of a Markdown file opened from its editor (peek.ts) shows the text as it is there, also what isn't saved: the editor had it rendered
// (POST ?render), and it takes the place of the file's here. It isn't kept up to date, as the editor is behind the peek.
(async function () {
    if (!window.unsavedAnswer)
        return;
    const preview = document.getElementById('markdown-preview')!;
    const emptyFile = document.getElementById('empty-file')!;
    // Not the saved text first, which would be taken for what is in the editor
    preview.style.visibility = 'hidden';
    try {
        const html = await window.unsavedAnswer;
        // (Where the page started: at the part of the text that the editor shows)
        const scroller = sourceScrollers.ofPreview(preview);
        const line = scroller.readTopLine();
        preview.innerHTML = html;
        emptyFile.hidden = preview.childElementCount > 0;
        document.getElementById('unsaved-notice')!.hidden = false;
        if (line !== null && line > 1)
            scroller.writeTopLine(line);
        void markdownRendering.render([...preview.children]);
    } catch {
        notify(textsOf('markdown-texts').unsavedNotShown, 'danger', { sticky: true });
    } finally {
        preview.style.visibility = '';
    }
})();
