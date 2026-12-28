using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;
using Notes.Features.Markdown.Preview;

namespace Notes.Features.Markdown.References.InEditor;

/// <summary>
/// Answers <c>POST ?suggestions</c>: how the reference whose start is in the body can go on. In the body rather than the address, as it is a
/// part of a text that isn't saved.
/// </summary>
public sealed class ReferenceSuggestionsHandler(UnsavedMarkdown unsaved, ReferenceSuggestions suggestions) : IEntryPostAction
{
    public string Parameter => "suggestions";
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (string? written, IActionResult? refusal) = await unsaved.ReadAsync(request);
        return written is null ? refusal!
            : new JsonResult(await suggestions.ForAsync(written, new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host)));
    }
}
