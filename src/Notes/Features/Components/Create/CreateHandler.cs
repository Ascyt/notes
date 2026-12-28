using Microsoft.AspNetCore.Mvc;
using Notes.Features.Components.CreateOther;
using Notes.Features.EntryActions;

namespace Notes.Features.Components.Create;

/// <summary>Answers <c>?create=</c>: makes something new in the directory.</summary>
public sealed class CreateHandler(NewEntryCreator entries, ListCreator lists, RedirectCreator redirects, EntryTexts texts) : IEntryPostAction
{
    public const string CreateParameter = "create";

    public string Parameter => CreateParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request) => request.Value switch
    {
        "file" => await entries.CreateFileAsync(request),
        "directory" => await entries.CreateDirectoryAsync(request),
        "list" => await lists.CreateAsync(request),
        "redirect" => await redirects.CreateAsync(request),
        _ => new BadRequestObjectResult(texts.InvalidRequest)
    };
}
