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
public sealed class DefinitionChangesHandler(ListDefinitionHandler definitionHandler, ListDefinitionStore definitions,
    SentDefinitions sentDefinitions, SharedDefinitions shared, ItemsSurveyor surveyor, SettingsSaving saving, OwnFileStore files, StorageOperations operations, FragmentAnswers answers) : IEntryPostAction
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

        string directory = request.PhysicalPath;
        SentDefinition read = sentDefinitions.Read(request.User, directory, sent);
        if (read.Errors.Count > 0)
            return SettingsSaving.Failed(StatusCodes.Status400BadRequest, read.ErrorText);
        string? saved = files.ReadText(directory, OwnFile.ListDefinition);
        if (saved is null || definitions.Get(directory).Definition is not { } before || read.Definition is not { } after
            || ListDefinitionChange.Between(before, after).IsEmpty)
            return new NoContentResult();
        ItemsSurvey survey = await surveyor.SurveyAsync(request.User, shared.ListsToChangeWith(directory), before, after,
            request.Context.RequestAborted);
        return survey.IsEmpty
            ? new NoContentResult()
            : answers.Of(request.Context, new FragmentView("/Pages/ListDefinitionEditor/_DefinitionChangesModal.cshtml", new _DefinitionChangesModal
            {
                Survey = survey,
                OtherLists = shared.UsersKnownTo(request.User, directory),
                Version = FileVersions.Of(saved),
                WhyNotNow = operations.WhyNoneMayBegin
            }));
    }
}
