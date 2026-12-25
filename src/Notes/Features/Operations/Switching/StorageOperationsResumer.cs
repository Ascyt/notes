using Notes.Features.Bridges;
using Notes.Features.Components.Upload;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Operations.Switching;

/// <summary>
/// Catches up with what was left while storage operations were switched off, once they are on again: uploaded archives are unzipped, and folders
/// archived or not as the configurations say. (Idle folders are zipped by their job.)
/// </summary>
public sealed class StorageOperationsResumer(StorageOperationsSwitch storageSwitch, UploadedArchiveUnzipper uploadedArchives,
    ArchivingReconciler reconciler, EntryLocks entryLocks, EntryLocations locations, ILogger<StorageOperationsResumer> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        storageSwitch.SwitchedOn += Resume;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        storageSwitch.SwitchedOn -= Resume;
        return Task.CompletedTask;
    }

    private void Resume()
    {
        // (Apart from the request that switched them on: it is the app that catches up, not that admin)
        using (ExecutionContext.SuppressFlow())
            _ = Task.Run(ResumeAsync);
    }

    private async Task ResumeAsync()
    {
        try
        {
            uploadedArchives.StartWaiting();
            if (!reconciler.TakeIsBehind())
                return;
            // (All of the tree, as for the soft restart: nothing is changed by a user meanwhile)
            using (await entryLocks.EnterAsync(locations.All.Where(location => !location.IsArchive).Select(location => location.PhysicalPath)))
                await reconciler.ReconcileEverywhereAsync();
        }
        catch (Exception e)
        {
            // (Nobody awaits this)
            logger.LogError(e, "Could not catch up with what was left while storage operations were switched off; a soft restart does it again");
        }
    }
}
