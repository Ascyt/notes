using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;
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
public sealed class ListDefinitionHandler(FolderConfigStore configs, ListDefinitionStore definitions, ListDefinitionReader reader,
    ListDefinitionSchema schema, SettingsSaving saving, EntryLocks entryLocks, HistoryService history, AccessTree tree, ListTexts texts,
    ConfigTexts configTexts, EntryTexts entryTexts, ILogger<ListDefinitionHandler> logger) : IEntryPostAction, IEntryDeleteAction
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
        string? saved = definitions.ReadText(physicalPath);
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
        string path = configs.ListDefinitionPathOf(directory);
        history.BeforeChange(user, [path], text);
        configs.WriteListDefinition(directory, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
        return Saved(text);
    }

    public async Task<IActionResult> DeleteAsync(EntryRequest request)
    {
        if (RefusalToChange(request) is { } refusal)
            return refusal;
        string directory = request.PhysicalPath;
        using (await entryLocks.EnterAsync(directory))
        {
            string path = configs.ListDefinitionPathOf(directory);
            if (!File.Exists(path))
                return new NotFoundObjectResult(texts.NoDefinition);
            try
            {
                history.BeforeChange(request.User, [path]);
                configs.DeleteListDefinition(directory);
                history.AfterChange(request.User, [path], HistoryChangeKind.Change);
                return new NoContentResult();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "Could not delete {path}", path);
                return Failed(StatusCodes.Status500InternalServerError, configTexts.CantBeWritten);
            }
        }
    }

    /// <summary>For whoever may not see it either, there is no such thing.</summary>
    private IActionResult? RefusalToChange(EntryRequest request) => AccessOf(request.User, request.PhysicalPath) switch
    {
        ConfigAccess.ReadAndWrite => null,
        ConfigAccess.Read => Failed(StatusCodes.Status403Forbidden, texts.CantChange),
        _ => new NotFoundObjectResult(entryTexts.PathNotFound)
    };
}
