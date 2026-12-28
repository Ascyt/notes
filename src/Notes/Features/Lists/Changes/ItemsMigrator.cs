using System.Security.Claims;
using Notes.Features.Bridges;
using Notes.Features.Editor;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.Operations;
using Notes.Features.OwnFiles;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Lists.Changes;

/// <summary>A definition that is saved with its items following it.</summary>
/// <param name="PhysicalDirectory">The directory whose definition it is.</param>
/// <param name="Lists">The directories (physical) whose items follow it: that one, and the lists that take their fields from it.</param>
/// <param name="Before">The definition that the items follow now.</param>
/// <param name="Text">The new definition as it is saved.</param>
/// <param name="DeletedValues">The removed fields whose values are deleted too.</param>
public sealed record ItemsChange(string PhysicalDirectory, IReadOnlyList<string> Lists, ListDefinition Before, ListDefinition After, string Text,
    IReadOnlySet<string> DeletedValues);

/// <summary>What came of it: null if it is all done, otherwise why nothing was changed or saved.</summary>
public sealed record ItemsChangeResult(int StatusCode, string? Refusal)
{
    public static ItemsChangeResult Done { get; } = new(StatusCodes.Status200OK, null);

    /// <summary>Whether someone cancelled it.</summary>
    public bool IsCancelled { get; init; }
}

/// <summary>
/// Saves the definition of a list and changes its items to follow it, all or nothing, as one storage operation
/// (docs/development/storage-operations.md, Changing the items of a list). For whoever holds the locks of all of its lists, and checked
/// that the user may change the definition.
/// </summary>
public sealed class ItemsMigrator(ItemsOfUser items, ItemChecker checker, FileContentsWriter writer, LiveDocuments documents, OwnFileStore ownFiles,
    HistoryService history, StorageOperations operations, FolderUses folderUses, EntryLocations locations, Config config, ListTexts texts,
    IHostApplicationLifetime lifetime, ILogger<ItemsMigrator> logger)
{
    /// <summary>Someone may type in an item that is edited live just as it is changed: how often it is tried again.</summary>
    private const int MostTries = 5;

    /// <summary>For tests: called once all items are checked, before any is put in place.</summary>
    public Action? AllChecked { get; set; }

    /// <param name="operationId">The id the page that waits for it knows it by.</param>
    /// <param name="began">Told once it is in the list of operations.</param>
    public async Task<ItemsChangeResult> RunAsync(ClaimsPrincipal user, ItemsChange change, Guid? operationId, Action<StorageOperation> began)
    {
        if (operations.WhyNoneMayBegin is { } switchedOff)
            return new ItemsChangeResult(StatusCodes.Status409Conflict, switchedOff + " " + texts.CanBeSavedWithoutItems);

        string directory = change.PhysicalDirectory;
        IReadOnlyList<string> changeable = [.. change.Lists.SelectMany(list => items.In(user, list).Changeable)];
        using WorkProgress work = new(WorkSteps.ChangingItems, lifetime.ApplicationStopping);
        using RunningOperation operation = operations.Begin(OperationKind.ChangingItems, directory, work, user, announced: false, id: operationId,
            entries: [.. changeable.Select(path => new OperationEntry(locations.ToVirtualPath(path)))]);
        began(operation.Operation);
        try
        {
            // (Also once the request that asked for it was answered)
            using IDisposable uses = await folderUses.UseThoseWithAsync(change.Lists, work);
            int changed = await ChangeAsync(user, change, changeable, operation, work);
            operation.EndAs(new OperationEnd(OperationOutcome.Done) { Entries = changed });
            return ItemsChangeResult.Done;
        }
        catch (OperationCanceledException) when (work.Token.IsCancellationRequested)
        {
            operation.EndAs(OperationOutcome.Stopped);
            return new ItemsChangeResult(StatusCodes.Status409Conflict,
                work.IsStoppedBySwitch ? operations.WhyNoneMayBegin ?? texts.ItemsCancelled : texts.ItemsCancelled) { IsCancelled = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "The items of {directory} could not be changed, nor its definition saved", directory);
            operation.EndAs(OperationEnd.Failed(e) with { Message = texts.ItemsNotChanged });
            return new ItemsChangeResult(StatusCodes.Status409Conflict, texts.ItemsNotChanged);
        }
    }

    /// <returns>How many items were changed.</returns>
    private async Task<int> ChangeAsync(ClaimsPrincipal user, ItemsChange change, IReadOnlyList<string> changeable, RunningOperation operation,
        WorkProgress work)
    {
        ItemMigration migration = new(change.After, ListDefinitionChange.Between(change.Before, change.After), change.DeletedValues);
        using FileContentsBatch batch = writer.BeginBatch();
        List<string> live = [];

        // What each becomes, written right away, so that not all of them are in memory
        work.Begin(WorkPhases.CheckingEntries, changeable.Count);
        foreach (string path in changeable)
        {
            work.ThrowIfCancelled();
            if (await ChangedAsync(path) is { } changed)
            {
                operation.Announce();
                if (changed.Item.IsLive)
                    live.Add(path);
                else
                    await batch.AddAsync(path, changed.Item.BytesWith(changed.Text), changed.Item.Stamp);
            }
            work.Add(files: 1);
        }

        AllChecked?.Invoke();
        work.Finish();
        work.Begin(WorkPhases.PlacingEntries, batch.Count);
        string[] all = [ownFiles.PathOf(change.PhysicalDirectory, OwnFile.ListDefinition), .. batch.Paths];
        history.BeforeChange(user, all);
        batch.PutInPlace(last: () => ownFiles.Write(change.PhysicalDirectory, OwnFile.ListDefinition, change.Text), placed: () => work.Add(files: 1));
        history.AfterChange(user, all, HistoryChangeKind.Change);

        // As one more editor of each. (Last, as what others have typed since couldn't be told from it to put it back)
        int inEditors = 0;
        foreach (string path in live)
            if (await ChangeLiveAsync(path))
                inEditors++;
        return batch.Count + inEditors;

        async Task<(ItemText Item, string Text)?> ChangedAsync(string path)
        {
            if (await items.ReadAsync(path) is not { } item || checker.ProblemsOf(item.Text, change.Before).Count > 0)
                return null;
            string? text = migration.TextFor(item.Text);
            return text is null || text == item.Text || item.BytesWith(text).Length > config.Limits.MaxTextBytes ? null : (item, text);
        }

        async Task<bool> ChangeLiveAsync(string path)
        {
            for (int i = 0; i < MostTries; i++)
            {
                if (await ChangedAsync(path) is not var (item, text))
                    return false;
                // (Its editors may have left meanwhile: then it is a file like the others)
                bool isDone = item.IsLive
                    ? await documents.TakeSaveAsync(path, text, user, FileVersions.Of(item.Text)) == LiveSaveOutcome.Taken
                    : await writer.WriteAsync(path, item.BytesWith(text), text, [user], () => true,
                        () => Task.FromResult(FileStamp.Of(path) == item.Stamp)) == FileWriteOutcome.Written;
                if (isDone)
                    return true;
            }
            logger.LogWarning("{path} is being edited and could not be changed with the definition of its list", path);
            return false;
        }
    }
}
