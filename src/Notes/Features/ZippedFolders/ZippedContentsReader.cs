using System.Security.Claims;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>Something can't be done because of a folder that needs attention. The message says it to the user who asked for it.</summary>
public sealed class FolderNeedsAttentionException(string message) : Exception(message);

/// <summary>
/// Reads what a move, a rename or a delete has to know of the zipped folders it takes (docs/development/storage-operations.md, Moving, renaming
/// and deleting without unzipping): the names in their archives and the configurations, in memory. Nothing is unzipped, but for an archive that is
/// in another one: that one alone is unpacked into the app's data, read, and deleted.
/// </summary>
public sealed class ZippedContentsReader(EntryLocations locations, FolderArchiver archiver, ArchiveSettingsResolver resolver,
    FolderStates states, ArchivedFolders archives, FolderPasswords folderPasswords, FolderUses folderUses, FolderProblemFinder problemFinder,
    ProblemsForUsers problems, AccessTree tree, PasswordLocks passwordLocks, FolderConfigStore configs, ILogger<ZippedContentsReader> logger)
{
    /// <summary>What one reading goes by: who takes the folders, for what, and what was read so far.</summary>
    private sealed record Reading(ClaimsPrincipal User, FolderChange Change, WorkProgress Work, ZippedContents Contents);

    /// <summary>An archive on the disk (for one in another archive, where that was unpacked to), with what opens it.</summary>
    /// <param name="IsSecret">Whether what is in it is encrypted on the disk: by itself, or by an archive it is in.</param>
    private sealed record OpenArchive(ArchivedFolder Archived, string? Password, bool IsSecret);

    /// <summary>
    /// Reads the zipped folders that are one of the entries (physical paths, as requests have them) or inside them, and keeps them zipped until the
    /// result is disposed. Those that are unzipped are held in use, until <see cref="ZippedContents.StopUsingCopies"/>. One that the user may not
    /// open stays closed, and the check finds what it can't read in it.
    /// </summary>
    /// <param name="work">What they are read for: told what it waits for, and cancelled with it.</param>
    /// <exception cref="FolderNeedsAttentionException">If one can't be read, or one inside has a problem that forbids the change.</exception>
    /// <exception cref="ArchivePasswordNeededException">If the password of an encrypted one isn't known.</exception>
    /// <exception cref="IOException">If one can't be read for another reason (it is in use, the disk is full).</exception>
    public async Task<ZippedContents> ReadAsync(ClaimsPrincipal user, FolderChange change, IReadOnlyList<string> entries, WorkProgress work)
    {
        for (;;)
        {
            ZippedContents contents = new(locations);
            try
            {
                HashSet<string> unzipped = new(archives.UnzippedFolders(), StringComparer.OrdinalIgnoreCase);
                contents.Use(await folderUses.UseAllAroundAsync(entries, work));

                HashSet<string> held = new(StringComparer.OrdinalIgnoreCase);
                HashSet<string> closed = new(StringComparer.OrdinalIgnoreCase);
                // (In the order of FolderZipper.WhileZippedAsync, so that two of these never wait for each other)
                foreach (string folder in archives.ArchivedAtOrBelow(entries).Where(archives.IsZipped).Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (!MayOpen(user, folder) || (change == FolderChange.Delete && MayStayUnreadable(user, folder)))
                    {
                        _ = closed.Add(folder);
                        continue;
                    }
                    FolderState state = states.StateOf(folder);
                    await FolderStates.EnterGateAsync(state, work);
                    Volatile.Write(ref state.HeldBy, work);
                    contents.Hold(state);
                    _ = held.Add(folder);
                }

                // Zipped or unzipped before it was held: looked at again from the start
                bool hasChanged = archives.ArchivedAtOrBelow(entries).Any(folder => archives.MountedAt(folder) is not null
                    ? !unzipped.Contains(folder)
                    : archives.IsZipped(folder) && !held.Contains(folder) && !closed.Contains(folder));
                if (!hasChanged)
                {
                    // (Apart from the caller, which may be a request: an archive in an archive may be large)
                    await Task.Run(() =>
                    {
                        foreach (string folder in held.Where(archives.IsZipped))
                            Read(new Reading(user, change, work, contents), folder);
                    }, work.Token);
                    return contents;
                }
            }
            catch
            {
                contents.Dispose();
                throw;
            }
            contents.Dispose();
        }
    }

    private bool MayOpen(ClaimsPrincipal user, string folder)
        => tree.CanOpen(user, folder) && passwordLocks.FirstLocked(folder) is null;

    /// <summary>An admin deletes one that is known to be damaged without looking into it, which is the only way to get rid of it.</summary>
    private bool MayStayUnreadable(ClaimsPrincipal user, string folder)
        => tree.CanManageConfiguration(user)
           && problemFinder.ProblemsOf(folder).Any(problem => problem.Kind == FolderProblemKind.UnreadableArchive);

    /// <summary>Reads the zipped folder (physical, its gate is held) and the archived ones in its archive.</summary>
    private void Read(Reading reading, string folder)
    {
        FolderState state = states.StateOf(folder);
        if (problemFinder.IsKnownNotToOpen(folder, state) is { } known)
            throw NeedsAttention(reading, folder, known);

        ArchivedFolder archived = archives.FolderOf(folder);
        string? password = null;
        try
        {
            using IDisposable shown = reading.Contents.Show();
            password = PasswordToOpen(reading, folder, archived);
            ReadArchive(reading, folder, new OpenArchive(archived, password, IsSecret: password is not null));
        }
        catch (ArchiveUnreadableException e)
        {
            // (Nothing is shown any more: this is about what is on the disk)
            logger.LogError(e, "The archive of {folder} can't be read", folder);
            problemFinder.RememberUnopened(folder, state, archived, password);
            _ = problemFinder.Look(folder, state);
            throw NeedsAttention(reading, folder, state.Unopened?.Kind ?? FolderProblemKind.UnreadableArchive);
        }
    }

    private FolderNeedsAttentionException NeedsAttention(Reading reading, string folder, FolderProblemKind kind)
        => new(problems.Refusal(reading.User, new FolderWithProblem(folder, new FolderProblem(kind))));

    private string? PasswordToOpen(Reading reading, string folder, ArchivedFolder archived)
    {
        try
        {
            string? password = folderPasswords.PasswordToOpen(folder, archived);
            if (password is not null)
                reading.Contents.OpenedWithPasswordOf(resolver.Resolve(folder).SettingsFolder ?? folder);
            return password;
        }
        catch (ArchivePasswordNeededException e)
        {
            // (It may be one in an archive, whose address is only known while that is shown)
            throw new ArchivePasswordNeededException(e.Protection, reading.Contents.Archives);
        }
    }

    /// <summary>
    /// Reads one archive, and shows what is in it as if it were unzipped: each directory with what is in it and what its configuration says. Then
    /// the archived folders in it.
    /// </summary>
    /// <param name="folder">The archived folder (for one in an archive, where it would be if that were unzipped).</param>
    private void ReadArchive(Reading reading, string folder, OpenArchive archive)
    {
        ArchivedFolder archived = archive.Archived;
        ShownArchives shown = reading.Contents.Archives;
        string root = resolver.UnzippedDirectoryOf(folder);
        EntryLocation unzipped = new(locations.ToVirtualPath(folder), root, Normalize(folder), KeepsHistory: false, IsArchive: true);

        // What can fail first: either all of the archive is shown or nothing of it
        Dictionary<string, string> settingsTexts = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> withTwo = new(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<ArchiveEntry> entries = ArchiveReading.ReadSome(archived.ArchivePath, archived.Format, archive.Password,
            entry => !entry.IsDirectory && !IsOwnData(entry)
                     && (OwnFile.Configuration.Is(Path.GetFileName(entry.Path)) || OwnFile.Permissions.Is(Path.GetFileName(entry.Path))),
            (entry, contents) =>
            {
                using StreamReader reader = new(contents, Encoding.UTF8);
                // (Two of a kind, in different case: which of them counts can't be told, so nobody but admins gets anything there)
                if (!settingsTexts.TryAdd(PathOf(entry), reader.ReadToEnd()))
                    _ = withTwo.Add(Path.GetDirectoryName(PathOf(entry))!);
            }, reading.Work.Token);
        FolderConfigState SettingsIn(string directory)
            => withTwo.Contains(directory)
                ? new FolderConfigState(null, [$"{directory} has two configurations or two files with permissions."])
                : configs.Parse(settingsTexts.GetValueOrDefault(Path.Combine(directory, OwnFile.Configuration.Name)),
                    settingsTexts.GetValueOrDefault(Path.Combine(directory, OwnFile.Permissions.Name)), directory);
        List<(string Path, ArchiveEntry Entry)> found = [.. entries.Where(entry => !IsOwnData(entry)).Select(entry => (PathOf(entry), entry))];
        // (It couldn't be unzipped either)
        if (found.Where(pair => !pair.Entry.IsDirectory).GroupBy(pair => pair.Path).FirstOrDefault(same => same.Count() > 1) is { } twice)
            throw new ArchiveUnreadableException($"{archived.ArchivePath} has {twice.Key} twice.");

        List<string> directories = [];
        Dictionary<string, List<ArchiveEntry>> archivesIn = new(StringComparer.OrdinalIgnoreCase);
        AddDirectory(root);
        foreach ((string path, ArchiveEntry entry) in found)
        {
            string directory = entry.IsDirectory ? path : Path.GetDirectoryName(path)!;
            AddDirectory(directory);
            if (entry.IsDirectory)
                continue;
            shown.AddEntry(directory, new FileInfo(path));
            if (ArchivedFolder.ArchivePathsIn(directory).Any(archivePath => IsSame(archivePath, path)))
                (archivesIn.TryGetValue(directory, out List<ArchiveEntry>? there) ? there : archivesIn[directory] = []).Add(entry);
        }
        // (The settings of the folder itself are those next to its archive)
        foreach (string directory in directories.Where(directory => directory != root))
            reading.Contents.SetConfiguration(directory, SettingsIn(directory));
        shown.Mount(unzipped);

        foreach (string directory in directories.Where(archivesIn.ContainsKey).Order(StringComparer.OrdinalIgnoreCase))
            ReadInner(reading, directory, archivesIn[directory].MaxBy(entry => entry.LastWriteTimeUtc ?? DateTime.MinValue)!, archive);

        string PathOf(ArchiveEntry entry) => FolderArchiver.TargetOf(root, entry.Path, archived.ArchivePath);

        // (With those above it: an archive needn't have an entry for each directory)
        void AddDirectory(string path)
        {
            if (!shown.AddDirectory(path))
                return;
            if (path != root)
            {
                string above = Path.GetDirectoryName(path)!;
                AddDirectory(above);
                shown.AddEntry(above, new DirectoryInfo(path));
            }
            directories.Add(path);
        }
    }

    /// <summary>Whether it is the folder's own data (its history), which is no part of the entries and may be large.</summary>
    private static bool IsOwnData(ArchiveEntry entry)
        => entry.Path.StartsWith(PathService.ReservedName + "/", StringComparison.Ordinal)
           || (entry.IsDirectory && entry.Path == PathService.ReservedName);

    /// <summary>
    /// Reads a directory in an archive that has an archive itself. What <see cref="FolderProblemFinder"/> looks for on the disk is looked for here,
    /// as this directory isn't there.
    /// </summary>
    /// <param name="innerArchive">The archive in the directory, as an entry of <paramref name="outer"/>.</param>
    private void ReadInner(Reading reading, string folder, ArchiveEntry innerArchive, OpenArchive outer)
    {
        ResolvedArchive resolved = resolver.Resolve(folder);
        // (Without a valid configuration nobody knows what it is: its archive stays an entry that nobody may read)
        if (!resolved.IsCertain)
            return;
        FolderProblemKind? problem = resolved.Settings is null ? FolderProblemKind.ArchiveNotTurnedOn
            : reading.Contents.Archives.EntriesIn(folder)!.Any(entry => !NextToArchive.IsItsOwn(entry.Name)) ? FolderProblemKind.FilesNextToArchive
            : null;
        if (problem is { } kind)
        {
            if (new FolderProblem(kind).Forbids(reading.Change) && problems.MayKnowOf(reading.User, folder))
                throw NeedsAttention(reading, folder, kind);
            return;
        }
        if (!MayOpen(reading.User, folder))
            return;

        string directory = archiver.NewCheckingDirectory(outer.Archived.WorkDirectory);
        try
        {
            ArchivedFolder inner = outer.Archived with { ArchivePath = Path.Combine(directory, Path.GetFileName(innerArchive.Path)) };
            _ = ArchiveReading.ReadSome(outer.Archived.ArchivePath, outer.Archived.Format, outer.Password, entry => entry.Path == innerArchive.Path,
                (_, contents) =>
                {
                    using FileStream file = new(inner.ArchivePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    reading.Work.Copy(contents, file);
                }, reading.Work.Token);

            string? password = null;
            try
            {
                password = PasswordToOpen(reading, folder, inner);
                ReadArchive(reading, folder, new OpenArchive(inner, password, outer.IsSecret || password is not null));
            }
            catch (ArchiveUnreadableException e)
            {
                logger.LogError(e, "The archive of {folder}, which is in another archive, can't be read", folder);
                throw NeedsAttention(reading, folder, ArchiveReading.NeedsAnotherPassword(inner.ArchivePath, inner.Format, password)
                    ? FolderProblemKind.WrongPassword
                    : FolderProblemKind.UnreadableArchive);
            }
        }
        finally
        {
            // (Encrypted by itself only, what was unpacked is as unreadable as it was)
            archiver.DeleteCheckingDirectory(directory, shred: outer.IsSecret);
        }
    }
}
