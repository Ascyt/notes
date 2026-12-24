using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;
using Notes.Features.Markdown.Preview;

namespace Notes.Features.Markdown.CommonMark;

/// <summary>
/// Answers <c>POST ?commonMark</c>: the body (<see cref="UnsavedMarkdown"/>) as Markdown for elsewhere, for the page of it that is opened from
/// the editor in a peek (FileView.ts). As plain text; 422 with the reason if there is no translation.
/// </summary>
public sealed class TranslateUnsavedHandler(UnsavedMarkdown unsaved, MarkdownPreviews previews) : IEntryPostAction
{
    public string Parameter => MarkdownTranslation.Parameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (string? text, IActionResult? refusal) = await unsaved.ReadAsync(request);
        if (text is null)
            return refusal!;

        HttpRequest http = request.Request;
        MarkdownTranslation translation = await previews.TranslateAsync(text, new MarkdownPage(request.PhysicalPath, request.User, http.Host.Host),
            $"{http.Scheme}://{http.Host}");
        request.Response.Headers.CacheControl = "no-store";
        return new ContentResult
        {
            Content = translation.Text ?? translation.WhyNone,
            ContentType = "text/plain; charset=utf-8",
            StatusCode = translation.Text is null ? StatusCodes.Status422UnprocessableEntity : StatusCodes.Status200OK
        };
    }
}
