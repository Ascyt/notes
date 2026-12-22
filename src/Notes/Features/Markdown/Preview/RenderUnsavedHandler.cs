using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Editor;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Markdown.Preview;

/// <summary>
/// Answers <c>POST ?render</c>: the body, the text of a markdown file as it is in the editor, rendered as it would be once it is saved, for the
/// preview that is opened from there (markdown-unsaved.ts). Nothing is saved. For whoever may write the file, who could save the text and look at
/// it anyway.
/// </summary>
public sealed class RenderUnsavedHandler(Config config, AccessTree tree, MarkdownPreviews previews, FragmentAnswers answers, EditorTexts texts,
    EntryTexts entryTexts) : IEntryPostAction
{
    public string Parameter => "render";
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (!File.Exists(request.PhysicalPath) || !MarkdownTitles.IsMarkdown(request.PhysicalPath))
            return new NotFoundObjectResult(entryTexts.FileNotFound);
        if (!tree.GetAccess(request.User, request.PhysicalPath).CanWrite)
            return new ObjectResult(texts.CantChange) { StatusCode = StatusCodes.Status403Forbidden };

        if (await TextFiles.ReadAtMostAsync(request.Request.Body, config.Limits.MaxTextBytes) is not { } bytes)
            return new ObjectResult(texts.TooLongToSave(ByteSizes.Format(config.Limits.MaxTextBytes))) { StatusCode = StatusCodes.Status413PayloadTooLarge };
        if (SaveHandler.DecodeOrNull(bytes) is not { } text)
            return new BadRequestObjectResult(texts.NotUtf8);

        RenderedMarkdown rendered = await previews.RenderAsync(text,
            new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host));
        return answers.Of(request.Context, new FragmentView("/Features/Markdown/Preview/_MarkdownBlocks.cshtml",
            new _MarkdownBlocks { Blocks = rendered.Blocks }));
    }
}
