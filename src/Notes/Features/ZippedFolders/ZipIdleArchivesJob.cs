namespace Notes.Features.ZippedFolders;

/// <summary>
/// Zips the archived folders that are unzipped and weren't used for a while (<see cref="ArchivesConfig.ZipAfterMinutes"/>). First it brings
/// what is on disk in line with the configurations where that can change without a configuration being saved: folders below an
/// <c>onLowestLevel</c> one that came to hold files are archived, and ones whose archiving was turned off while they were in use are undone.
/// </summary>
/// <remarks>
/// It waits for nothing: a folder that an operation of a user holds (its lock), or that is being zipped or unzipped (its gate), is left for
/// the next run. Waiting would hold what it took meanwhile, and keep whatever waits for that waiting too (a zipping can take hours).
/// </remarks>
public sealed class ZipIdleArchivesJob(ArchivingReconciler reconciler, FolderZipper zipper, ILogger<ZipIdleArchivesJob> logger)
{
    public const string Id = "zip-idle-archives";

    public async Task RunAsync()
    {
        await reconciler.ReconcileLowestLevelsAsync();

        int zipped = await zipper.ZipIdleAsync();
        if (zipped > 0)
            logger.LogInformation("Zipped {count} archived folder(s) that weren't used for a while", zipped);
    }
}
