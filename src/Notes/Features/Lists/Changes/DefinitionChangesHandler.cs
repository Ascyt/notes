using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Editor;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Operations;
using Notes.Features.OwnFiles;
using Notes.Pages.ListDefinitionEditor;

namespace Notes.Features.Lists.Changes;

/// <summary>
/// Answers <c>POST ?definitionChanges</c>: the dialog that says what the definition in the body would change in the items, and asks whether it
/// should. 204 if no item would change. Nothing is saved.
/// </summary>
public sealed class DefinitionChangesHandler(ListDefinitionHandler definitionHandler, ListDefinitionStore definitions, ListDefinitionReader reader,
    ItemsSurveyor surveyor, SettingsSaving saving, OwnFileStore files, StorageOperations operations, FragmentAnswers answers) : IEntryPostAction
{
    public string Parameter => "definitionChanges";
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (definitionHandler.RefusalToChange(request) is { } refusal)
            return refusal;
        (string? sent, IActionResult? unreadable) = await saving.ReadAsync(request);
        if (sent is null)
            return unreadable!;
        ParseResult<ListDefinition> after = reader.Read(sent);
        if (!after.IsValid)
            return SettingsSaving.Failed(StatusCodes.Status400BadRequest, after.ErrorText);

        string directory = request.PhysicalPath;
        string? saved = files.ReadText(directory, OwnFile.ListDefinition);
        if (saved is null || definitions.Get(directory).Definition is not { } before || ListDefinitionChange.Between(before, after.Value!).IsEmpty)
            return new NoContentResult();
        ItemsSurvey survey = await surveyor.SurveyAsync(request.User, directory, before, after.Value!, request.Context.RequestAborted);
        return survey.IsEmpty
            ? new NoContentResult()
            : answers.Of(request.Context, new FragmentView("/Pages/ListDefinitionEditor/_DefinitionChangesModal.cshtml", new _DefinitionChangesModal
            {
                Survey = survey,
                Version = FileVersions.Of(saved),
                WhyNotNow = operations.WhyNoneMayBegin
            }));
    }
}
