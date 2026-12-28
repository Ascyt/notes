using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Components.Create;
using Notes.Features.EntryActions;
using Notes.Features.Lists;

namespace Notes.Features.Components.CreateOther;

/// <summary>Body of <c>?create=list</c>.</summary>
/// <param name="FieldsFrom">The path of the list with the fields, as in a definition; null or empty for fields of its own.</param>
public sealed record NewListRequest([property: JsonRequired] string? FieldsFrom);

/// <summary>Makes a directory that is a list (docs/usage/organizing.md, Creating something else).</summary>
public sealed class ListCreator(NewEntryCreator entries, ListDefinitionStore lists, SentDefinitions sentDefinitions, AccessTree tree,
    CreateOtherTexts texts, ListTexts listTexts, EntryTexts entryTexts)
{
    /// <summary>The path of the list that the new directory is in.</summary>
    public const string FromAbove = "..";

    public async Task<IActionResult> CreateAsync(EntryRequest request)
        => await request.ReadJsonAsync<NewListRequest>() is { } sent
            ? await entries.CreateDirectoryAsync(request, newDirectory => NewListAt(request.User, newDirectory, sent.FieldsFrom ?? ""))
            : new BadRequestObjectResult(entryTexts.InvalidRequest);

    /// <summary>What makes the directory (physical path, not there yet) a list with those fields, if the user may do that.</summary>
    private NewList NewListAt(ClaimsPrincipal user, string newDirectory, string fieldsFrom)
    {
        // Whoever may create a directory in a list may open that, and gives the new one nothing but its fields
        if (fieldsFrom == FromAbove && Path.GetDirectoryName(newDirectory) is { } directory && lists.Get(directory).Definition is not null)
            return new NewList(ListDefinitionSchema.DefinitionFromAbove);
        if (tree.GetConfigAccess(user, newDirectory) != ConfigAccess.ReadAndWrite)
            return new NewList(null, new ObjectResult(texts.CantDefineList) { StatusCode = StatusCodes.Status403Forbidden });
        if (fieldsFrom == "")
            return new NewList(Definition: null);

        // (The same answer whatever is wrong with the path, as it would tell what is there)
        string definition = ListDefinitionSchema.DefinitionFrom(fieldsFrom);
        return sentDefinitions.Read(user, newDirectory, definition).Errors.Count == 0
            ? new NewList(definition)
            : new NewList(null, new BadRequestObjectResult(listTexts.NoListToTakeFrom(texts.FieldsFrom, fieldsFrom)));
    }
}
