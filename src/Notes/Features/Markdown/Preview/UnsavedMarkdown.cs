using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Editor;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Markdown.Preview;

/// <summary>
/// The text of a markdown file as it is in the editor, sent to be shown in another way without saving it. For whoever may write the file, who
/// could save the text and look at it anyway.
/// </summary>
public sealed class UnsavedMarkdown(Config config, AccessTree tree, EditorTexts texts, EntryTexts entryTexts)
{
    /// <returns>The text in the body of the request, or the answer that refuses it.</returns>
    public async Task<(string? Text, IActionResult? Refusal)> ReadAsync(EntryRequest request)
    {
        if (!File.Exists(request.PhysicalPath) || !MarkdownTitles.IsMarkdown(request.PhysicalPath))
            return (null, new NotFoundObjectResult(entryTexts.FileNotFound));
        if (!tree.GetAccess(request.User, request.PhysicalPath).CanWrite)
            return (null, new ObjectResult(texts.CantChange) { StatusCode = StatusCodes.Status403Forbidden });

        if (await TextFiles.ReadAtMostAsync(request.Request.Body, config.Limits.MaxTextBytes) is not { } bytes)
            return (null, new ObjectResult(texts.TooLongToSave(ByteSizes.Format(config.Limits.MaxTextBytes))) { StatusCode = StatusCodes.Status413PayloadTooLarge });
        return SaveHandler.DecodeOrNull(bytes) is { } text ? (text, null) : (null, new BadRequestObjectResult(texts.NotUtf8));
    }
}
