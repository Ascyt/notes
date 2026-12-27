using System.Collections.Concurrent;
using System.Diagnostics;
using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Brings what is on disk in line with the configurations: turns archiving on and off (<see cref="ArchivingSwitch"/>) wherever they say so now.
/// </summary>
public sealed class ArchivingReconciler(EntryLocations locations, FolderConfigStore configs, ArchiveSettingsResolver resolver,
    ArchivedFolders archives, FolderProblemFinder problemFinder, ArchivingSwitch archivingSwitch, StorageOperations operations,
    ILogger<ArchivingReconciler> logger)
{
    /// <summary>The <c>onLowestLevel</c> folders found (by physical path), for <see cref="ReconcileLowestLevelsAsync"/>.</summary>
    private readonly ConcurrentDictionary<string, byte> _lowestLevelFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether something was left as it was on the disk, as storage operations are switched off.</summary>
    private int _isBehind;

    /// <summary>
    /// Whether something wasn't turned on or off since this was asked last, as storage operations were switched off: then everything is to be
    /// looked at again once they are on (<see cref="Operations.Switching.StorageOperationsResumer"/>).
    /// </summary>
    public bool TakeIsBehind() => Interlocked.Exchange(ref _isBehind, 0) != 0;

    /// <summary>The folder is left as it is while storage operations are switched off: turning it on or off would move all that is in it.</summary>
    private OperationEnd LeaveAsItIs()
    {
        Volatile.Write(ref _isBehind, 1);
        return new OperationEnd(OperationOutcome.Stopped, OperationReason.SwitchedOff);
    }

    /// <summary>
    /// Turns archiving off and on where the configurations say so now, at or below the directory (physical): after a configuration was saved,
    /// at the start, and for <c>onLowestLevel</c> folders by the job (folders that came to hold files). Each folder it turns on or off under
    /// its lock (<see cref="EntryLocks"/>): the caller's, or taken if no other operation holds it. What can't be done now (in use) is logged,
    /// and done the next time. The folders that couldn't be turned off or on, with how that ended.
    /// </summary>
    /// <param name="waits">
    /// As for <see cref="ArchivingSwitch.TurnOffAsync"/>. Without it (the job), what a user cancelled turning off is left for the next start, and
    /// folders that were archived around archived ones are turned off too (<see cref="ArchiveSettingsResolver.GivesWay"/>).
    /// </param>
    /// <param name="operationId">The id the page that waits for it knows turning off <paramref name="root"/> by (<see cref="StorageOperations.IdNamedBy"/>).</param>
    public async Task<Dictionary<string, OperationEnd>> ReconcileAsync(string root, bool waits = true, Guid? operationId = null)
    {
        // Those below it are found again (what the configurations say now)
        foreach (string known in _lowestLevelFolders.Keys.Where(known => IsSameOrInside(known, root)))
            _ = _lowestLevelFolders.TryRemove(known, out _);

        Dictionary<string, OperationEnd> failed = new(StringComparer.OrdinalIgnoreCase);
        // Turning one off brings what is in it to light (archived folders that were in its archive): looked at again, a few rounds at most
        for (int round = 0; round < 8; round++)
        {
            (List<string> turnOff, List<string> turnOn) = Differences(root, givingWay: !waits);
            turnOff.RemoveAll(failed.ContainsKey);
            // (Nothing inside one that couldn't be turned off: its contents are still in its copy, where they don't stay)
            turnOn.RemoveAll(folder => failed.Keys.Any(stuck => IsSameOrInside(folder, stuck)
                                                                 || IsSameOrInside(folder, resolver.UnzippedDirectoryOf(stuck))));
            if (turnOff.Count == 0 && turnOn.Count == 0)
                break;

            if (turnOff.Count > 0)
            {
                // The job would undo what a user cancelled: left for the next start
                if (!waits)
                    foreach (string cancelled in turnOff.Where(archivingSwitch.WasCancelled).ToList())
                    {
                        failed[cancelled] = new OperationEnd(OperationOutcome.Stopped, OperationReason.Cancelled);
                        _ = turnOff.Remove(cancelled);
                    }
                await TurnOffAsync(turnOff, waits, operationId is null ? null : (Normalize(root), operationId.Value), failed);
                // What is to be turned on is looked for again: the contents of those turned off are where they belong now
                continue;
            }

            foreach (string folder in turnOn)
            {
                if (!operations.AreSwitchedOn)
                {
                    failed[folder] = LeaveAsItIs();
                    continue;
                }
                try
                {
                    await archivingSwitch.ConvertAsync(folder, waits);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(e, "Could not make {folder} an archived folder now; tried again later", folder);
                    failed[folder] = OperationEnd.Failed(e);
                }
            }
        }
        return failed;
    }

    /// <summary>
    /// Turns off the folders, each an operation of its own, several told together (<see cref="OperationBatch"/>). The app's only where
    /// nothing keeps it from being done now (<see cref="ArchivingSwitch.NothingKeepsFromTurningOff"/>), always in a batch, which tells a failure
    /// once; the others are left for the next time, without an operation. Those that weren't turned off are added to <paramref name="failed"/>.
    /// </summary>
    /// <param name="asked">The folder that a page waits for, and the id it knows that operation by.</param>
    private async Task TurnOffAsync(List<string> folders, bool waits, (string Folder, Guid Id)? asked, Dictionary<string, OperationEnd> failed)
    {
        if (!operations.AreSwitchedOn)
        {
            foreach (string folder in folders)
                failed[folder] = LeaveAsItIs();
            return;
        }
        bool isAskedFor = operations.IsAskedFor;
        if (!isAskedFor)
            foreach (string busy in folders.Where(folder => !archivingSwitch.NothingKeepsFromTurningOff(folder)).ToList())
            {
                failed[busy] = new OperationEnd(OperationOutcome.Stopped, OperationReason.InUse);
                _ = folders.Remove(busy);
            }
        if (folders.Count == 0)
            return;

        using OperationBatch? batch = folders.Count > 1 || !isAskedFor
            ? operations.BeginBatch(OperationKind.TurningOff,
                folders.Select(folder => new BatchItem(folder, isAskedFor ? null : archivingSwitch.LastFailureOf(folder))))
            : null;
        foreach (string folder in folders)
        {
            Guid? id = asked is { } page && IsSame(page.Folder, folder) ? page.Id : null;
            OperationEnd end = await archivingSwitch.TurnOffAsync(folder, waits, batch is null ? null : new OperationContext(Batch: batch), id);
            if (end.IsDone)
                continue;
            logger.LogWarning("Archiving of {folder} is turned off, but it couldn't be undone now ({outcome}, {reason}); tried again later",
                folder, end.Outcome, end.Reason);
            failed[folder] = end.Reason == OperationReason.SwitchedOff ? LeaveAsItIs() : end;
        }
    }

    /// <summary>
    /// The folders at or below the directory (physical; also inside those that are unzipped) whose archiving is to be turned off (archived on
    /// disk, while the configurations certainly say they aren't), and those to be turned on (archived as they say, not on disk yet: also the
    /// lowest level below an <c>onLowestLevel</c> folder). The outermost first. Not those that hold an archive besides other entries while they
    /// aren't archived (<see cref="ArchivedFolders.IsOrdinaryWithArchive"/>): nobody turned that off.
    /// </summary>
    /// <param name="givingWay">Whether those that were archived around archived folders are to be turned off (<see cref="ArchiveSettingsResolver.GivesWay"/>).</param>
    private (List<string> TurnOff, List<string> TurnOn) Differences(string root, bool givingWay)
    {
        List<string> turnOff = [];
        List<string> turnOn = [];
        foreach ((string directory, bool onDisk) in archives.DirectoriesAtOrBelow(root))
        {
            // (Remembered for the job, which converts what comes to hold files below it)
            if (configs.Get(directory).Config?.OwnArchive is { Enabled: true, OnLowestLevel: true })
                _ = _lowestLevelFolders.TryAdd(Normalize(directory), 0);
            ResolvedArchive resolved = resolver.Resolve(directory);
            if (onDisk && (resolved is { IsCertain: true, Settings: null } || (givingWay && resolver.GivesWay(directory))))
                turnOff.Add(directory);
            else if (!onDisk && resolved.Settings is not null && !archives.IsLocation(directory) && !locations.HoldsBridge(directory))
                turnOn.Add(directory);
        }
        return (turnOff, turnOn);
    }

    /// <summary>
    /// <see cref="ReconcileAsync"/> for the root and every bridge (at the start, and by the soft restart): also finds the <c>onLowestLevel</c>
    /// folders again, those in unzipped folders included, and then what needs attention (<see cref="FolderProblemFinder.LookForProblemsEverywhere"/>). The caller holds the locks of all locations (<see cref="EntryLocks"/>).
    /// </summary>
    public async Task ReconcileEverywhereAsync()
    {
        foreach (EntryLocation location in locations.All.Where(location => !location.IsArchive).ToList())
        {
            // (Walks every directory of the location, which takes a while with many)
            logger.LogInformation("Checking which folders of {location} are to be archived or not", location.PhysicalPath);
            Stopwatch stopwatch = Stopwatch.StartNew();
            _ = await ReconcileAsync(location.PhysicalPath);
            logger.LogInformation("Checked {location} after {seconds:0.0} s", location.PhysicalPath, stopwatch.Elapsed.TotalSeconds);
        }
        problemFinder.LookForProblemsEverywhere();
    }

    /// <summary>
    /// After something was put into the directory (physical: a file created or uploaded, a folder copied or moved in): below an
    /// <c>onLowestLevel</c> folder, it or what is in it may hold files now, and is archived at once, so that it is one like the others right
    /// away (unzipped, with its mark). Elsewhere nothing happens. Each is only turned on or off if no other operation holds something in it: the
    /// job does it later then. The caller holds the lock of the directory (<see cref="EntryLocks"/>) where that is to happen at once
    /// (<see cref="NewEntryLocks"/>).
    /// </summary>
    public async Task ArchiveLowestLevelAfterChangeAsync(string physicalDirectory)
    {
        string directory = archives.WhereItIsNow(physicalDirectory);
        if (Directory.Exists(directory) && resolver.IsBelowLowestLevel(directory))
            _ = await ReconcileAsync(archives.OuterOf(directory));
    }

    /// <summary>
    /// Converts the folders below each <c>onLowestLevel</c> folder that came to hold files (a background job). Those found at the start or when
    /// a configuration was saved; one inside an archived folder only while that is unzipped. Waits for nothing: a folder that an operation
    /// holds, or that is being zipped or unzipped, is left for the next run.
    /// </summary>
    public async Task ReconcileLowestLevelsAsync()
    {
        foreach (string folder in _lowestLevelFolders.Keys.ToList())
            if (Directory.Exists(folder))
                _ = await ReconcileAsync(folder, waits: false);
            else
                _ = _lowestLevelFolders.TryRemove(folder, out _);

        // Unzipped ones whose archiving was turned off, but which were in use then (not those a user cancelled)
        List<string> turnedOff = [.. archives.UnzippedFolders().Where(folder => resolver.Resolve(folder) is { IsCertain: true, Settings: null }
                                                                             && !archivingSwitch.WasCancelled(folder))];
        await TurnOffAsync(turnedOff, waits: false, asked: null, []);
    }
}
