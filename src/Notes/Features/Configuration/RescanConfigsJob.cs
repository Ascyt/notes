namespace Notes.Features.Configuration;

/// <summary>
/// Brings the index of the configuration files in line with the disk (<see cref="FolderConfigStore.Rescan"/>), and the users' preferences
/// (<see cref="Preferences.Users.UserPreferencesStore.Rescan"/>): a file added, changed or deleted on the server by hand counts once this found it. Walks every location, so on a large or slow disk it takes a while; it waits for
/// nothing and nothing waits for it. Then it looks for archived folders that need attention (<see
/// cref="ZippedFolders.Problems.FolderProblemFinder.LookForProblemsEverywhere"/>). A run that comes while the last one still walks is left out.
/// </summary>
public sealed class RescanConfigsJob(FolderConfigStore configs, Preferences.Users.UserPreferencesStore preferences,
    ZippedFolders.Problems.FolderProblemFinder problemFinder, ILogger<RescanConfigsJob> logger)
{
    public const string Id = "rescan-configs";

    private static int _running;

    public void Run()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
            return;
        try
        {
            System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
            configs.Rescan();
            preferences.Rescan();
            problemFinder.LookForProblemsEverywhere();
            logger.LogDebug("Looked through the configurations on disk in {milliseconds} ms", took.ElapsedMilliseconds);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }
}
