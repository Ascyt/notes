using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.Lists;
using Notes.Features.OwnFiles;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Components.Create;

/// <summary>What makes a new directory a list.</summary>
/// <param name="Definition">The text of its definition, or null if that is still to be written: the new directory then opens with it.</param>
/// <param name="Refusal">Why it can't be made, which keeps the directory from being made at all.</param>
public sealed record NewList(string? Definition, IActionResult? Refusal = null);

/// <summary>
/// Makes a file or directory in a directory, named by its <c>newFileName</c> or <c>newDirectoryName</c> with the time put in
/// (docs/preferences/listing.md), and redirects to it (a file to its editor).
/// </summary>
public sealed class NewEntryCreator(IPathService path, AccessTree tree, EntryLocks entryLocks, ZippedFolders.NewEntryLocks newEntryLocks,
    FolderConfigStore configs, HistoryService history, LimitsConfig limits, TimeProvider time, CreateTexts texts, EntryTexts entryTexts,
    NameTexts nameTexts, ZippedFolders.ArchivedFolders archives, ZippedFolders.ArchivingReconciler reconciler, EntryOptions entryOptions,
    ListDefinitionStore lists, OwnFileStore ownFiles)
{
    public Task<IActionResult> CreateFileAsync(EntryRequest request) => CreateAsync(request, isFile: true, newList: null);

    /// <param name="newList">
    /// What makes it a list from the start (<see cref="NewList"/>), given where the directory will be; null for an ordinary directory.
    /// </param>
    public Task<IActionResult> CreateDirectoryAsync(EntryRequest request, Func<string, NewList>? newList = null)
        => CreateAsync(request, isFile: false, newList);

    private async Task<IActionResult> CreateAsync(EntryRequest request, bool isFile, Func<string, NewList>? newList)
    {
        (ClaimsPrincipal user, string physicalDirectory) = (request.User, request.PhysicalPath);
        // The format was checked where it was set (with any time, as the placeholders are digits only)
        ResolvedOptions options = entryOptions.For(user, physicalDirectory, isDirectory: true);
        string format = isFile ? options.NewFileName : options.NewDirectoryName;
        if (NewNameFormat.Apply(format, time.GetLocalNow()) is not { } formatted || NewNames.Check(formatted, out string newName) is not null)
            return new BadRequestObjectResult(entryTexts.InvalidRequest);
        // A taken name gets a number before a file's extension (a directory has none: its dots are part of its name)
        string extension = isFile ? Path.GetExtension(newName) : "";
        string baseName = newName[..^extension.Length];

        // (Its settings, which get an entry for a new file, and stand for the names in it)
        using (await entryLocks.EnterOrRefuseAsync(newEntryLocks.PathFor(physicalDirectory)))
        {
            // It may have been made an archived folder while this waited: then it is in its unzipped copy now
            physicalDirectory = archives.WhereItIsNow(physicalDirectory);
            // Checked under the lock: the directory could otherwise be moved, or another made in its place, after it was checked
            if (!Directory.Exists(physicalDirectory))
                return new NotFoundObjectResult(entryTexts.DirectoryNotFound);
            // Creating in a directory the user may not read would tell them which names are taken in it
            if (!tree.GetAccess(user, physicalDirectory).CanRead)
                return new ObjectResult(entryTexts.NoReadAccessToDirectory) { StatusCode = StatusCodes.Status403Forbidden };

            // A name that is taken is skipped (the user can see all names in the directory)
            string name = baseName + extension;
            for (int n = 1; !newEntryLocks.IsFree(Path.Combine(physicalDirectory, name)); n++)
                name = $"{baseName}_{n}{extension}";
            // (The number may make it too long)
            if (NewNames.Check(name, out _) is { } problem)
                return new BadRequestObjectResult(nameTexts.Problem(problem));
            if (entryOptions.IsShortNameIn(user, physicalDirectory, name))
                return new BadRequestObjectResult(nameTexts.TakenByRedirect(name));

            string newPhysicalPath = Path.Combine(physicalDirectory, name);
            if (!tree.GetAccess(user, newPhysicalPath).CanCreate)
                return new ObjectResult(texts.CantCreateHere(isFile)) { StatusCode = StatusCodes.Status403Forbidden };
            if (limits.IsTooLong(path.ToVirtualPath(newPhysicalPath)))
                return new BadRequestObjectResult(nameTexts.PathTooLong(path.ToVirtualPath(newPhysicalPath), limits.MaxPathBytes));

            NewList? asList = newList?.Invoke(newPhysicalPath);
            if (asList?.Refusal is { } refusal)
                return refusal;

            // The configuration of the directory gets an entry for a new file, and a new list its definition
            string[] changed = isFile ? [newPhysicalPath, .. configs.SettingsPathsOf(physicalDirectory)]
                : asList?.Definition is not null ? [newPhysicalPath, ownFiles.PathOf(newPhysicalPath, OwnFile.ListDefinition)] : [newPhysicalPath];
            history.BeforeChange(user, changed);
            // A new file is there to be written: it opens in the editor, not as the (empty) preview of a markdown file. So is the definition of
            // a list that has none yet
            string view = isFile ? "?edit" : asList is { Definition: null } ? "?" + ListDefinitionHandler.DefinitionParameter : "";
            if (isFile)
            {
                if (lists.ForItem(newPhysicalPath) is { } list)
                {
                    await File.WriteAllTextAsync(newPhysicalPath, NewItem.TextFor(list));
                    view += NewItem.StartOfName;
                }
                else
                    await File.WriteAllTextAsync(newPhysicalPath, "");
                configs.FileAdded(physicalDirectory, name);
            }
            else
            {
                _ = Directory.CreateDirectory(newPhysicalPath);
                if (asList?.Definition is { } definition)
                    ownFiles.Write(newPhysicalPath, OwnFile.ListDefinition, definition);
            }
            history.AfterChange(user, changed, HistoryChangeKind.Change);

            // Below an onLowestLevel folder, a directory that holds a file now is archived right away
            if (isFile)
                await reconciler.ArchiveLowestLevelAfterChangeAsync(physicalDirectory);

            return new RedirectResult(VirtualPaths.ToAddress(path.ToVirtualPath(newPhysicalPath)) + view);
        }
    }
}
