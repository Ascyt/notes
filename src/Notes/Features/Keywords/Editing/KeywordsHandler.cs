using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using static Notes.Features.Configuration.SettingsSaving;

namespace Notes.Features.Keywords.Editing;

/// <summary>What the dialog is told once its parts are saved.</summary>
/// <param name="HasSome">Whether anything is set now, which the button shows.</param>
/// <param name="Warning">What is still wrong with the file, or null.</param>
public sealed record SavedKeywords(bool HasSome, string? Warning);

/// <summary>What the dialog is told if they weren't: what is wrong, by the part it is in.</summary>
public sealed record RefusedKeywords(IReadOnlyDictionary<string, string> Problems);

/// <summary>
/// Answers <c>POST ?keywords</c>: saves the parts of the keywords of an entry that were changed, sent as an object with their texts
/// (<c>{ "keywords": "[…]" }</c>). They are shown by <see cref="KeywordsDialog"/>.
/// </summary>
public sealed class KeywordsHandler(KeywordsEditing editing, SettingsSaving saving, KeywordsDialogTexts texts) : IEntryPostAction
{
    public const string KeywordsParameter = "keywords";

    public string Parameter => KeywordsParameter;
    public AccessNeeded Needs => AccessNeeded.ChangesKeywords;

    public Task<IActionResult> PostAsync(EntryRequest request)
        => saving.SaveAsync(request, text => Task.FromResult(Save(request, text, isFile: false)), text => Save(request, text, isFile: true));

    private IActionResult Save(EntryRequest request, string body, bool isFile)
    {
        if (PartsIn(body) is not { } parts || parts.Any(part => part.Value is null || !KeywordsEditing.PartsOf(isFile).Contains(part.Key)))
            return Failed(StatusCodes.Status400BadRequest, texts.NotTheParts);

        KeywordsSaving result = editing.Save(request.User, request.PhysicalPath, parts!);
        return result.Conflict is { } conflict ? Failed(StatusCodes.Status409Conflict, conflict)
            : result.Problems.Count > 0 ? new ObjectResult(new RefusedKeywords(result.Problems)) { StatusCode = StatusCodes.Status400BadRequest }
            : new OkObjectResult(new SavedKeywords(editing.HasSome(request.PhysicalPath), editing.WarningOf(request.User, request.PhysicalPath)));
    }

    private static Dictionary<string, string?>? PartsIn(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
