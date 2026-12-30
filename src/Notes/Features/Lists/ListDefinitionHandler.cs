using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Editor;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Lists.Changes;
using Notes.Features.Operations;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Pages.ListDefinitionEditor;
using static Notes.Features.Configuration.SettingsSaving;

namespace Notes.Features.Lists;

/// <summary>
/// Answers <c>?listdef</c>: the definition that makes a directory a list. A GET is made into a page (another view of the directory, see
/// <see cref="CreateView"/>), a POST saves the text as it was sent, but for the former names of fields
/// (<see cref="ListDefinitionText"/>), once it is checked completely, and a DELETE makes the directory an
/// ordinary one. The items only change with it if that is asked for (<see cref="ItemsMigrator"/>).
/// </summary>
/// <remarks>
/// Whoever may open the directory may read it, whoever may change the configuration of the directory may change it
/// (docs/development/security-specification.md, The definition of a list).
/// </remarks>
public sealed class ListDefinitionHandler(OwnFileStore files, ListDefinitionStore definitions, SentDefinitions sentDefinitions,
    SharedDefinitions shared, EntryLocks entryLocks, EntryLocations locations, ListDefinitionSchema schema, SettingsSaving saving,
    OwnFileChanges changes, AccessTree tree, ListTexts texts, EntryTexts entryTexts, ItemsMigrator migrator, OngoingWork ongoingWork, OperationNotifications notifications, PasswordLocks passwordLocks)
    : IEntryPostAction, IEntryDeleteAction
{
    public const string DefinitionParameter = "listdef";

    /// <summary>Asks for the items to be changed too, with the value <see cref="ChangeItems"/>.</summary>
    public const string ItemsParameter = "items";
    public const string ChangeItems = "change";

    /// <summary>The removed fields whose values are deleted in the items, comma-separated.</summary>
    public const string DeleteValuesParameter = "deleteValues";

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
        string offered = DefinitionToStartWith(user, physicalPath);
        WrittenDefinition? written = definitions.WrittenIn(physicalPath);
        return new ListDefinitionView
        {
            VirtualPath = virtualPath,
            IsReadOnly = access != ConfigAccess.ReadAndWrite,
            HasDefinition = saved is not null,
            Contents = saved ?? offered,
            DefaultContents = offered,
            Schema = schema.Json,
            // (Where the user may not open it, its path is only in the text)
            FieldsFrom = written is not null && definitions.SourceOf(physicalPath, written) is { } source && tree.CanOpen(user, source)
                ? locations.ToVirtualPath(source) : null,
            UsedBy = UsersKnownTo(user, physicalPath),
            Warning = definitions.Get(physicalPath) is { IsInvalid: true } invalid
                ? texts.SavedIsInvalid + "\n" + ParseResult<ListDefinition>.Failed(invalid.Errors).ErrorText
                : null
        };
    }

    /// <summary>What the editor has where there is no definition: directly inside of a list the fields of that one, if they could be saved so.</summary>
    private string DefinitionToStartWith(ClaimsPrincipal user, string physicalPath)
    {
        string fromAbove = ListDefinitionSchema.DefinitionFromAbove;
        return sentDefinitions.Read(user, physicalPath, fromAbove) is { Definition: not null, Errors.Count: 0 } ? fromAbove : ListDefinitionSchema.EmptyDefinition();
    }

    /// <summary>The other lists (virtual paths) with the fields of this one that the user may open.</summary>
    public IReadOnlyList<string> UsersKnownTo(ClaimsPrincipal user, string physicalPath)
        => [.. shared.UsersKnownTo(user, physicalPath).Select(list => list.VirtualPath)];

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        if (RefusalToChange(request) is { } refusal)
            return refusal;
        IQueryCollection query = request.Request.Query;
        bool changesItems = query[ItemsParameter] == ChangeItems;
        if (!changesItems && (query.ContainsKey(ItemsParameter) || query.ContainsKey(DeleteValuesParameter)))
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        if (!changesItems)
            return await saving.SaveAsync(request, text => Task.FromResult(Save(request, text)), _ => NotFound());

        // (Can take long, and then goes on after the answer, with the lock of the directory)
        string[] deletedValues = query[DeleteValuesParameter].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries);
        return await ongoingWork.RunAsync(request.Request, request.User, async going =>
        {
            using IDisposable unlocked = passwordLocks.CarryBeyondRequest(() => going.IsAnswered)();
            return await saving.SaveAsync(request, text => SaveWithItemsAsync(request, text, deletedValues, going), _ => NotFound(),
                alsoLocked: () => shared.ListsToChangeWith(request.PhysicalPath));
        });
    }

    private NotFoundObjectResult NotFound() => new(entryTexts.PathNotFound);

    /// <summary>Why the text can't be saved in place of the definition that is there now, or null.</summary>
    private ObjectResult? RefusalOf(EntryRequest request, SentDefinition read)
        => read.Errors.Count > 0 ? Failed(StatusCodes.Status400BadRequest, read.ErrorText)
            : FileVersions.OfRequest(request.Request) is { } version
              && version != FileVersions.Of(files.ReadText(request.PhysicalPath, OwnFile.ListDefinition) ?? "")
                ? Failed(StatusCodes.Status412PreconditionFailed, texts.ChangedMeanwhile)
                : null;

    private IActionResult Save(EntryRequest request, string text)
    {
        if (RefusalOf(request, sentDefinitions.Read(request.User, request.PhysicalPath, text)) is { } refusal)
            return refusal;
        text = ListDefinitionText.WithoutFormerNames(text);
        changes.Save(request.User, request.PhysicalPath, OwnFile.ListDefinition, text);
        return Saved(text);
    }

    private async Task<IActionResult> SaveWithItemsAsync(EntryRequest request, string text, string[] deletedValues, OngoingWork.Work going)
    {
        (ClaimsPrincipal user, string directory, string virtualPath) = (request.User, request.PhysicalPath, request.VirtualPath);
        SentDefinition read = sentDefinitions.Read(user, directory, text);
        if (RefusalOf(request, read) is { } refusal)
            return refusal;
        ListDefinition? before = definitions.Get(directory).Definition;
        ListDefinition? after = read.Definition;
        ListDefinitionChange? change = before is null || after is null ? null : ListDefinitionChange.Between(before, after);
        if (deletedValues.FirstOrDefault(name => change?.Removed.Any(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) != true)
            is { } unknown)
            return Failed(StatusCodes.Status400BadRequest, texts.NoRemovedField(unknown));
        // (There is nothing the items could follow)
        if (change is null or { IsEmpty: true })
            return Save(request, text);
        // (They were looked for before the locks were taken, and one that isn't locked can't be waited for while others are)
        IReadOnlyList<string> lists = shared.ListsToChangeWith(directory);
        if (!lists.All(entryLocks.IsHeldHere))
            return Failed(StatusCodes.Status409Conflict, texts.AnotherListUsesIt);

        text = ListDefinitionText.WithoutFormerNames(text);
        ItemsChangeResult result = await migrator.RunAsync(user, new ItemsChange(directory, lists, before!, after!, text,
                new HashSet<string>(deletedValues, StringComparer.OrdinalIgnoreCase)), StorageOperations.IdNamedBy(request.Request),
            operation => going.MayBeAnswered(operation, () =>
            {
                ContentResult saved = Saved(text);
                saved.StatusCode = StatusCodes.Status202Accepted;
                return saved;
            }));
        // (Its editor shows it as saved then: they are told wherever they are. Why it failed is told by the operation)
        if (await going.EndAsync() && result.IsCancelled)
            await notifications.TellFailureAsync(UserClaims.IdOf(user), texts.PutBack(VirtualPaths.ToAddress(virtualPath), result.Refusal!), virtualPath);
        return result.Refusal is { } why ? Failed(result.StatusCode, why) : Saved(text);
    }

    public async Task<IActionResult> DeleteAsync(EntryRequest request)
        => RefusalToChange(request) ?? await changes.DeleteAsync(request, OwnFile.ListDefinition, texts.NoDefinition);

    /// <summary>For whoever may not see it either, there is no such thing.</summary>
    internal IActionResult? RefusalToChange(EntryRequest request) => AccessOf(request.User, request.PhysicalPath) switch
    {
        ConfigAccess.ReadAndWrite => null,
        ConfigAccess.Read => Failed(StatusCodes.Status403Forbidden, texts.CantChange),
        _ => new NotFoundObjectResult(entryTexts.PathNotFound)
    };
}
