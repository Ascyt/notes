using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// Finds what needs attention with the archived folders (docs/development/storage-operations.md, Directories that need attention), and
/// remembers it in <see cref="FolderProblems"/>.
/// </summary>
public sealed class FolderProblemFinder(EntryLocations locations, ArchiveSettingsResolver resolver, ArchivePasswords passwords,
    FolderProblems problems, FolderStates states, ArchivedFolders archives, FolderPasswords folderPasswords, UnzippedCopies copies,
    ILogger<FolderProblemFinder> logger)
{
    /// <summary>
    /// The problems of the directory (its physical path, or that of its unzipped copy) as they were found last. Nothing is read from the disk.
    /// </summary>
    public IReadOnlyList<FolderProblem> ProblemsOf(string physicalDirectory) => problems.Of(archives.OuterOf(physicalDirectory));

    /// <summary>
    /// Looks at the directory (its physical path, or that of its unzipped copy) now, and remembers what problems it has; those that are gone are
    /// forgotten. While it is being zipped or unzipped, it isn't looked at (it is at the end of that), and what was found last is the answer.
    /// </summary>
    public IReadOnlyList<FolderProblem> LookForProblems(string physicalDirectory)
    {
        string folder = archives.OuterOf(physicalDirectory);
        // Most directories have nothing to do with archives
        if (states.Find(folder) is null && archives.MountedAt(folder) is null && problems.Of(folder).Count == 0 && ArchivedFolders.ArchiveFileOf(folder) is null)
            return [];

        FolderState state = states.StateOf(folder);
        if (!state.Gate.Wait(0))
            return problems.Of(folder);
        try
        {
            return Look(folder, state);
        }
        finally
        {
            _ = state.Gate.Release();
        }
    }

    /// <summary>
    /// Looks at every directory of every location (at the start, by the soft restart and by the job that looks for what was changed on the
    /// server). What is zipped meanwhile is left as it was found last.
    /// </summary>
    public void LookForProblemsEverywhere()
    {
        foreach (EntryLocation location in locations.All.Where(location => !location.IsArchive).ToList())
            foreach ((string directory, _) in archives.DirectoriesAtOrBelow(location.PhysicalPath))
                _ = LookForProblems(directory);
        ForgetProblemsOfGone();
    }

    /// <summary>Forgets the problems of folders that are no longer there: moved, deleted, or zipped with the folder they are in.</summary>
    public void ForgetProblemsOfGone()
    {
        foreach (string folder in problems.All.Select(found => found.Folder).Distinct(StringComparer.OrdinalIgnoreCase))
            if (!Directory.Exists(folder))
            {
                // (With what is known of it: another one may get its name. Its gate stays, which something may hold.)
                FolderState state = states.StateOf(folder);
                (state.Unopened, state.TypedPassword, state.LastFailure) = (null, null, null);
                (state.CouldNotBeTurnedOff, state.LostItsCopy) = (false, false);
                problems.Set(folder, []);
            }
    }

    /// <summary>
    /// Looks at the entries (physical paths, as requests have them) and everything in them now, before something takes them: the first folder
    /// whose problem forbids the change, or null. What is in a zipped folder isn't looked at.
    /// </summary>
    /// <param name="concerns">Which of the folders (physical) count.</param>
    public FolderWithProblem? ProblemAgainst(FolderChange change, IEnumerable<string> physicalPaths, Func<string, bool> concerns)
    {
        foreach (string path in physicalPaths.Where(Directory.Exists))
            foreach ((string directory, _) in archives.DirectoriesAtOrBelow(archives.OuterOf(path)))
                if (LookForProblems(directory).FirstOrDefault(problem => problem.Forbids(change)) is { } problem && concerns(directory))
                    return new FolderWithProblem(directory, problem);
        return null;
    }

    /// <summary>
    /// As <see cref="ProblemAgainst"/>, for turning off what the configuration of the folder (physical) archives: itself, or those below it
    /// that it archives with <c>onLowestLevel</c>.
    /// </summary>
    public FolderWithProblem? ProblemAgainstTurningOff(string folderPath)
    {
        string folder = Normalize(folderPath);
        return ProblemAgainst(FolderChange.TurningOff, [folder],
            directory => IsSame(directory, folder) || (resolver.Resolve(directory).SettingsFolder is { } settingsFolder && IsSame(settingsFolder, folder)));
    }

    /// <summary>As <see cref="LookForProblems"/>, for who holds the gate of the folder.</summary>
    internal IReadOnlyList<FolderProblem> Look(string folder, FolderState state)
    {
        try
        {
            IReadOnlyList<FolderProblem> found = FindProblems(folder, state);
            foreach (FolderProblem problem in found.Except(problems.Of(folder)))
                logger.LogWarning("{folder} needs attention: {problem}", folder, problem);
            problems.Set(folder, found);
            return found;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not look at {folder} for what needs attention", folder);
            return problems.Of(folder);
        }
    }

    private List<FolderProblem> FindProblems(string folder, FolderState state)
    {
        if (resolver.IsLocationRoot(folder))
            return [];
        if (archives.MountedAt(folder) is { } lost && UnzippedCopies.IsLost(folder, lost.PhysicalPath))
            copies.UnmountLostCopy(folder, lost, state);
        if (!Directory.Exists(folder))
            return [];

        List<FolderProblem> found = [];
        EntryLocation? mounted = archives.MountedAt(folder);
        ResolvedArchive resolved = resolver.Resolve(folder);
        string? archive = ArchivedFolders.ArchiveFileOf(folder);
        if (mounted is not null || archive is not null)
        {
            string nextToIt = string.Join('/', EntriesNextToArchive(folder).Order(StringComparer.Ordinal));
            if (mounted is null && resolved is { IsCertain: true, Settings: null })
            {
                if (nextToIt != "" || state.CouldNotBeTurnedOff)
                    found.Add(new FolderProblem(FolderProblemKind.ArchiveNotTurnedOn));
            }
            // (Without a valid configuration nobody knows what it is: the configuration is what needs attention then)
            else if (mounted is not null || resolved.Settings is not null)
            {
                if (nextToIt != "")
                    found.Add(new FolderProblem(FolderProblemKind.FilesNextToArchive, nextToIt));
                if (mounted is null && IsKnownNotToOpen(folder, state) is { } closed)
                    found.Add(new FolderProblem(closed));
            }
        }
        if (mounted is not null)
        {
            if (UnzippedCopies.UnknownArchives(folder, mounted.PhysicalPath).Count > 0)
                found.Add(new FolderProblem(FolderProblemKind.ArchiveChanged));
            if (states.IsIdle(state) && resolved.Settings is { Encrypted: true } && !passwords.Knows(resolved.SettingsFolder ?? folder))
                found.Add(new FolderProblem(FolderProblemKind.NeedsPassword));
            if (state.LastFailure is { } reason)
                found.Add(new FolderProblem(FolderProblemKind.LastZippingFailed) { Reason = reason });
        }
        if (state.LostItsCopy)
            found.Add(new FolderProblem(FolderProblemKind.CopyGone));
        return found;
    }

    /// <summary>The names in the folder (physical) that aren't its own: neither its configuration nor its archive.</summary>
    internal static List<string> EntriesNextToArchive(string folder)
        => [.. Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false })
            .Select(path => Path.GetFileName(path))
            .Where(name => !NextToArchive.IsItsOwn(name))];

    /// <summary>Why the zipped folder's archive is known not to open, or null if that isn't known of the archive that is there now.</summary>
    internal FolderProblemKind? IsKnownNotToOpen(string folder, FolderState state)
        => state.Unopened is { } unopened && ArchivedFolders.ArchiveFileOf(folder) is { } archive && unopened.Archive == ArchiveStamp.Of(archive)
           && (unopened.Kind != FolderProblemKind.WrongPassword || unopened.PasswordHash == folderPasswords.PasswordHashFor(folder))
            ? unopened.Kind
            : null;

    /// <summary>
    /// The unzipping of the folder failed as its archive couldn't be opened: why, which is known until the archive or the password is another
    /// one. (Transient errors, as a file in use, say nothing about the archive.)
    /// </summary>
    internal void RememberUnopened(string folder, FolderState state, ArchivedFolder archived, string? password)
    {
        try
        {
            state.Unopened = new UnopenedArchive(
                ArchiveReading.NeedsAnotherPassword(archived.ArchivePath, archived.Format, password)
                    ? FolderProblemKind.WrongPassword
                    : FolderProblemKind.UnreadableArchive,
                ArchiveStamp.Of(archived.ArchivePath), folderPasswords.PasswordHashFor(folder));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not tell why the archive of {folder} can't be opened", folder);
        }
    }
}
