using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;
using Notes.Features.Markdown.Preview;

namespace Notes.Features.Markdown.References.InEditor;

/// <summary>
/// Answers <c>POST ?references</c>: where the references are in the body (<see cref="UnsavedMarkdown"/>), as it is in the editor, and their
/// colors. Nothing is saved.
/// </summary>
public sealed class EditorReferencesHandler(UnsavedMarkdown unsaved, EditorReferences references) : IEntryPostAction
{
    public string Parameter => "references";
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (string? text, IActionResult? refusal) = await unsaved.ReadAsync(request);
        return text is null ? refusal!
            : new JsonResult(await references.FindAsync(text, new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host)));
    }
}
