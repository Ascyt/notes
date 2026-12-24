using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Markdown.Preview;

/// <summary>
/// Answers <c>POST ?render</c>: the body (<see cref="UnsavedMarkdown"/>), rendered as it would be once it is saved, for the preview that is
/// opened from the editor (markdown-unsaved.ts).
/// </summary>
public sealed class RenderUnsavedHandler(UnsavedMarkdown unsaved, MarkdownPreviews previews, FragmentAnswers answers) : IEntryPostAction
{
    public string Parameter => "render";
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (string? text, IActionResult? refusal) = await unsaved.ReadAsync(request);
        if (text is null)
            return refusal!;

        RenderedMarkdown rendered = await previews.RenderAsync(text,
            new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host));
        return answers.Of(request.Context, new FragmentView("/Features/Markdown/Preview/_MarkdownBlocks.cshtml",
            new _MarkdownBlocks { Blocks = rendered.Blocks }));
    }
}
