using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Operations;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Overwrites and deletes what nobody needs any more in the work directories, in the background: what zipping and unzipping left when the app
/// stopped, and what was unzipped of encrypted folders that were deleted.
/// </summary>
public sealed class LeftoverDeletion(EntryLocations locations, FolderArchiver archiver, IHostApplicationLifetime lifetime,
    ILogger<LeftoverDeletion> logger, StorageOperations? operations = null)
{
    /// <summary>
    /// Overwrites and deletes what zipping and unzipping left (found by <see cref="FolderArchiver.FindLeftovers"/>) without keeping the start
    /// waiting: nothing of it is used (the archive or the copy hold everything), so nothing needs it gone first. In the list of operations
    /// while it runs, for admins; stopped when the app stops, what is left is found again at the next start.
    /// </summary>
    public void DeleteInBackground(List<string> leftovers)
    {
        if (leftovers.Count == 0)
            return;

        WorkProgress work = new(WorkSteps.DeletingLeftovers, lifetime.ApplicationStopping);
        RunningOperation? operation = operations?.Begin(OperationKind.DeletingLeftovers, locations.Root.PhysicalPath, work,
            adminsOnly: true);
        logger.LogInformation("Deleting what is left of unzipped folders ({count} folder(s)) in the background", leftovers.Count);
        _ = Task.Run(() =>
        {
            try
            {
                archiver.DeleteLeftovers(leftovers, work);
            }
            catch (OperationCanceledException)
            {
                logger.LogInformation("Stopped deleting what zipping and unzipping left; what is left is deleted at the next start");
            }
            catch (Exception e)
            {
                logger.LogError(e, "Could not delete what zipping and unzipping left; it is deleted at the next start");
                operation?.EndAs(OperationEnd.Failed(e));
            }
            finally
            {
                operation?.Dispose();
                work.Dispose();
            }
        });
    }
}
