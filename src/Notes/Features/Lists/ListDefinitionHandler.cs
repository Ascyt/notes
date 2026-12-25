using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.OwnFiles;
using Notes.Pages.ListDefinitionEditor;
using static Notes.Features.Configuration.SettingsSaving;

namespace Notes.Features.Lists;

/// <summary>
/// Answers <c>?listdef</c>: the definition that makes a directory a list. A GET is made into a page (another view of the directory, see
/// <see cref="CreateView"/>), a POST saves the text as it was sent, once it is checked completely, and a DELETE makes the directory an
/// ordinary one. No item is ever changed.
/// </summary>
/// <remarks>
/// Whoever may open the directory may read it, whoever may change the configuration of the directory may change it
/// (docs/development/security-specification.md, The definition of a list).
/// </remarks>
public sealed class ListDefinitionHandler(OwnFileStore files, ListDefinitionStore definitions, ListDefinitionReader reader,
    ListDefinitionSchema schema, SettingsSaving saving, OwnFileChanges changes, AccessTree tree, ListTexts texts, EntryTexts entryTexts)
    : IEntryPostAction, IEntryDeleteAction
{
    public const string DefinitionParameter = "listdef";

    public string Parameter => DefinitionParameter;

    // (Who may do what depends on whether there is a definition: see RefusalToChange)
    public AccessNeeded Needs => AccessNeeded.Known;

    /// <summary>What the user may do with the definition of the directory; also whether they may make one, where there is none.</summary>
    public ConfigAccess AccessOf(ClaimsPrincipal user, string physicalPath)
        => !Directory.Exists(physicalPath) || !tree.CanOpen(user, physicalPath) ? ConfigAccess.None
            : tree.GetConfigAccess(user, physicalPath) == ConfigAccess.ReadAndWrite ? ConfigAccess.ReadAndWrite
            : definitions.Get(physicalPath).IsMissing ? ConfigAccess.None
            : ConfigAccess.Read;

    /// <summary>The page, or null if there is none for the user.</summary>
    public ListDefinitionView? CreateView(ClaimsPrincipal user, string virtualPath, string physicalPath)
    {
        ConfigAccess access = AccessOf(user, physicalPath);
        if (access == ConfigAccess.None)
            return null;
        string? saved = files.ReadText(physicalPath, OwnFile.ListDefinition);
        string empty = schema.EmptyDefinition();
        return new ListDefinitionView
        {
            VirtualPath = virtualPath,
            IsReadOnly = access != ConfigAccess.ReadAndWrite,
            HasDefinition = saved is not null,
            Contents = saved ?? empty,
            DefaultContents = empty,
            Schema = schema.Json,
            Warning = definitions.Get(physicalPath) is { IsInvalid: true } invalid
                ? texts.SavedIsInvalid + "\n" + ParseResult<ListDefinition>.Failed(invalid.Errors).ErrorText
                : null
        };
    }

    public async Task<IActionResult> PostAsync(EntryRequest request)
        => RefusalToChange(request)
           ?? await saving.SaveAsync(request, text => Task.FromResult(Save(request.User, request.PhysicalPath, text)),
               _ => new NotFoundObjectResult(entryTexts.PathNotFound));

    private IActionResult Save(ClaimsPrincipal user, string directory, string text)
    {
        ParseResult<ListDefinition> read = reader.Read(text);
        if (!read.IsValid)
            return Failed(StatusCodes.Status400BadRequest, read.ErrorText);
        changes.Save(user, directory, OwnFile.ListDefinition, text);
        return Saved(text);
    }

    public async Task<IActionResult> DeleteAsync(EntryRequest request)
        => RefusalToChange(request) ?? await changes.DeleteAsync(request, OwnFile.ListDefinition, texts.NoDefinition);

    /// <summary>For whoever may not see it either, there is no such thing.</summary>
    private IActionResult? RefusalToChange(EntryRequest request) => AccessOf(request.User, request.PhysicalPath) switch
    {
        ConfigAccess.ReadAndWrite => null,
        ConfigAccess.Read => Failed(StatusCodes.Status403Forbidden, texts.CantChange),
        _ => new NotFoundObjectResult(entryTexts.PathNotFound)
    };
}
