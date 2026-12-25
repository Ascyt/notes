using System.Collections.Concurrent;
using System.Text;
using Notes.Features.Bridges;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;

namespace Notes.Features.Configuration;

/// <summary>
/// Reads and writes the two files with the settings of each folder, its configuration (<see cref="PathService.ConfigFileName"/>) and its
/// permissions (<see cref="PathService.PermsFileName"/>), and keeps their file entries in step with the files of the folder. The parsed files are cached for as long as they don't change on disk.
/// </summary>
/// <remarks>
/// Whoever changes the files of a folder tells the store (<see cref="FileAdded"/>, <see cref="FileRenamed"/>, <see cref="FileRemoved"/>) while
/// still holding the lock of the folder or of its configuration (<see cref="EntryLocks"/>), and so does everything that writes either file (the path of the
/// configuration stands for both). The store takes no lock itself.
/// A file that is from an older version of the format (see <see cref="ConfigMigrator"/>) is always read as the current one: what the store
/// gives out is brought up to date, in memory. What is on disk is brought up to date by <see cref="MigrateAll"/> when the app starts, and by
/// any write (reads don't write: they don't hold the lock). A configuration from before the permissions had a file of their own has them in
/// it: they count instead of those in a <c>.perms.json</c> next to it, until a write moves them there (the new file first, so that the folder
/// is never without them).
/// </remarks>
public sealed partial class FolderConfigStore(EntryLocations locations, FolderSettingsReader reader, ILogger<FolderConfigStore> logger,
    ConfigTexts? texts = null, RequestLookups? lookups = null)
{
    /// <summary>By what a file that changed on disk is told apart from the one that was read; null where there is none.</summary>
    private sealed record Stamp(DateTime LastWriteUtc, long Length)
    {
        public static Stamp? Of(FileInfo? file) => file is { Exists: true } ? new Stamp(file.LastWriteTimeUtc, file.Length) : null;
    }

    private sealed record Cached(Stamp? Config, Stamp? Perms, FolderConfigState State);

    private readonly ConcurrentDictionary<string, Cached> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Which folders have a file with settings: for those it knows, no look at the disk is needed to find out.</summary>
    private readonly ConfigIndex _index = new(locations);

    /// <summary>How many times a file with settings was written by the app, so that a read knows whether a write came in between.</summary>
    private long _writes;

    /// <summary>
    /// What is at and below the physical path changed (came, went, or was replaced), as the operations tell the store. For what else keeps
    /// something about the entries in memory (the titles of markdown files), so that it hears of the app's changes from one place.
    /// </summary>
    public event Action<string>? EntriesChanged;

    /// <summary>The entry (file or directory) was renamed or moved from the first physical path to the second, and nothing else changed.</summary>
    public event Action<string, string>? EntriesMoved;

    /// <summary>The configuration file of the directory (for the unzipped copy of an archived folder, the one next to its archive).</summary>
    public string ConfigPathOf(string physicalDirectory)
        => Path.Combine(locations.ConfigDirectoryOf(physicalDirectory), PathService.ConfigFileName);

    /// <summary>The file with the permissions of the directory, next to <see cref="ConfigPathOf"/>.</summary>
    public string PermsPathOf(string physicalDirectory)
        => Path.Combine(locations.ConfigDirectoryOf(physicalDirectory), PathService.PermsFileName);

    /// <summary>Both files of the directory, whether they are there or not: what changes with the files in it (for the history).</summary>
    public string[] SettingsPathsOf(string physicalDirectory)
        => [ConfigPathOf(physicalDirectory), PermsPathOf(physicalDirectory)];

    /// <summary>
    /// What the folder's two files say: nothing if there is neither, otherwise what is in them, or why that can't be used. Inside a
    /// <see cref="ConfigReadScope"/>, and inside a request (<see cref="RequestLookups"/>), a folder is looked at on disk only the first time.
    /// </summary>
    public FolderConfigState Get(string physicalDirectory)
    {
        physicalDirectory = Path.TrimEndingDirectorySeparator(physicalDirectory);
        if (ConfigReadScope.TryGet(physicalDirectory, out FolderConfigState known))
            return known;

        FolderConfigState state = lookups is null ? Read(physicalDirectory) : lookups.Get("config", physicalDirectory, Read);
        ConfigReadScope.Remember(physicalDirectory, state);
        return state;
    }

    /// <summary>
    /// Goes up whenever what the settings of any folder say may have changed (after it did), so that what is made of all of them (the keywords)
    /// knows when to look again.
    /// </summary>
    public long SettingsVersion => Interlocked.Read(ref _settingsVersion);

    private long _settingsVersion;

    /// <summary>The folders (physical) that have a file with settings, of the locations that could be walked.</summary>
    public IReadOnlyCollection<string> DirectoriesWithSettings() => _index.All;

    private void SettingsChanged()
    {
        _ = Interlocked.Increment(ref _settingsVersion);
        RequestLookups.Changed();
    }

    /// <summary>How many times the settings of a folder were looked at on disk (for the tests that check a request reads each once).</summary>
    public long DiskReads => Interlocked.Read(ref _diskReads);

    private long _diskReads;

    private FolderConfigState Read(string physicalDirectory)
    {
        string path = ConfigPathOf(physicalDirectory);
        string configDirectory = Path.GetDirectoryName(path)!;
        if (_index.Knows(configDirectory))
        {
            // Most folders have no configuration of their own, and those that have one are read once: until the app changes it (or the
            // rescan finds it changed on the server), what was read is what it says
            if (!_index.Has(configDirectory))
                return FolderConfigState.Missing;
            if (_cache.TryGetValue(physicalDirectory, out Cached? known))
                return known.State;
        }

        _ = Interlocked.Increment(ref _diskReads);
        FileInfo config = new(path);
        FileInfo perms = new(PermsPathOf(physicalDirectory));
        (Stamp? configStamp, Stamp? permsStamp) = (Stamp.Of(config), Stamp.Of(perms));
        if (configStamp is null && permsStamp is null)
        {
            _ = _cache.TryRemove(physicalDirectory, out _);
            return FolderConfigState.Missing;
        }

        if (_cache.TryGetValue(physicalDirectory, out Cached? cached) && cached.Config == configStamp && cached.Perms == permsStamp)
            return cached.State;

        // A write between looking at the files and reading them could leave what was read cached as what the new ones say (which may have the
        // same time and length), or the two from different times: only what no write overtook is kept
        long writesBefore = Interlocked.Read(ref _writes);
        FolderConfigState loaded = Load(config, perms, physicalDirectory);
        if (Interlocked.Read(ref _writes) == writesBefore)
            _cache[physicalDirectory] = new Cached(configStamp, permsStamp, loaded);
        return loaded;
    }

    private FolderConfigState Load(FileInfo config, FileInfo perms, string physicalDirectory)
    {
        string? permsText;
        string? configText;
        try
        {
            // (The permissions last: a write that moves them out of an old configuration writes them first, so once it is the new one they are
            // there)
            configText = config.Exists ? ReadFile(config.FullName) : null;
            permsText = File.Exists(perms.FullName) ? ReadFile(perms.FullName) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read the settings of {directory}", physicalDirectory);
            return new FolderConfigState(null, [(texts ?? ConfigTexts.Default).CantBeRead]);
        }

        return Parse(configText, permsText, physicalDirectory);
    }

    /// <summary>What the texts of the two files say (null for one that isn't there), also of those that aren't on the disk (in an archive).</summary>
    internal FolderConfigState Parse(string? configText, string? permsText, string physicalDirectory)
    {
        if (configText is null && permsText is null)
            return FolderConfigState.Missing;

        FolderConfigState state = reader.Read(configText, permsText);
        if (state.IsInvalid)
            logger.LogWarning("The configuration of {directory} is invalid, so only admins have access there:\n{errors}", physicalDirectory,
                string.Join('\n', state.Errors));
        if (state.PermsErrors.Count > 0)
            logger.LogWarning("The permissions of {directory} are invalid, so only admins have access there:\n{errors}", physicalDirectory,
                string.Join('\n', state.PermsErrors));
        return state;
    }

    /// <summary>
    /// The text of the folder's configuration file, brought up to date if it is from an older version (as it is if that can't be done, which
    /// <see cref="Get"/> then says), or null if there is none.
    /// </summary>
    public string? ReadText(string physicalDirectory)
    {
        string path = ConfigPathOf(physicalDirectory);
        return File.Exists(path) ? reader.ConfigMigrator.Migrate(ReadFile(path)).Text : null;
    }

    /// <summary>
    /// The text of the folder's permissions, as <see cref="ReadText"/> gives that of its configuration: of its file, or out of a
    /// configuration from before they had one. Null if there are none.
    /// </summary>
    public string? ReadPermsText(string physicalDirectory)
    {
        string path = PermsPathOf(physicalDirectory);
        return (PermsInOldConfig(physicalDirectory) ?? (File.Exists(path) ? ReadFile(path) : null)) is { } text
            ? reader.PermsMigrator.Migrate(text).Text
            : null;
    }

    /// <summary>The permissions (the text of their file) that the folder's configuration on disk still has in it, or null if it hasn't.</summary>
    private string? PermsInOldConfig(string physicalDirectory)
    {
        string path = ConfigPathOf(physicalDirectory);
        return File.Exists(path) ? reader.ConfigMigrator.Migrate(ReadFile(path)).Perms : null;
    }

    /// <summary>
    /// Brings every file with settings of every location up to date on disk, which reading does only in memory, and finds them for the index
    /// (from then on, finding out whether a folder has one needs no look at the disk). Done when the app starts, before anything else uses the
    /// entries, and by the soft restart. A file that can't be brought up to date is left as it is, and logged (<see cref="Get"/> treats it as
    /// invalid). A location that can't be walked completely is logged, and looked at on disk as before.
    /// </summary>
    /// <returns>How many files were rewritten.</returns>
    public int MigrateAll()
    {
        int migrated = locations.All.Sum(location => MigrateAllIn(location));
        ReadAhead();
        SettingsChanged();
        return migrated;
    }

    /// <summary><see cref="MigrateAll"/> for one location (the root, a bridge, an unzipped archived folder).</summary>
    private int MigrateAllIn(EntryLocation location)
    {
        // (Walks every directory of the location, which takes a while with many)
        logger.LogInformation("Looking for configurations and permissions in {location}", location.PhysicalPath);
        if (WalkLocation(location) is not { } found)
            return 0;
        logger.LogInformation("Found {count} file(s) with configurations and permissions in {location}", found.Count, location.PhysicalPath);

        int migratedCount = 0;
        // (A folder's configuration before its permissions: it may still have those that count in it)
        foreach (FileInfo file in found.OrderBy(file => IsPermsFile(file.Name)))
        {
            string directory = file.DirectoryName!;
            bool isPerms = IsPermsFile(file.Name);
            ConfigMigrator migrator = isPerms ? reader.PermsMigrator : reader.ConfigMigrator;
            try
            {
                MigrationResult migrated = migrator.Migrate(ReadFile(file.FullName));
                if (migrated.Error is not null)
                    logger.LogError("{path} was not migrated: {error}", file.FullName, migrated.Error);
                else if (migrated.Changed)
                {
                    if (isPerms)
                        WritePermsText(directory, migrated.Text);
                    else
                        WriteText(directory, migrated.Text);
                    migratedCount++;
                    logger.LogInformation("Migrated {path} from {from} to {to}", file.FullName, migrated.From, migrator.Current);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "Could not migrate {path}", file.FullName);
            }
        }

        return migratedCount;
    }

    private static bool IsPermsFile(string name)
        => string.Equals(name, PathService.PermsFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Walks the location for its files with settings (and the definitions of lists) and puts them in the index, which from then on is the truth for it. Null (and the
    /// location is looked at on disk as before) if it can't be walked completely.
    /// </summary>
    private List<FileInfo>? WalkLocation(EntryLocation location)
    {
        long changesBefore = _index.Changes;
        List<FileInfo> found;
        try
        {
            found = ConfigIndex.Walk(location.PhysicalPath, isLocationRoot: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Could not look through {location} for its configurations; they are looked for on disk each time",
                location.PhysicalPath);
            _index.SetWalked(location.PhysicalPath, walked: false);
            return null;
        }

        // (What the app changed meanwhile was told to the index: what the walk didn't see yet is in it already, and is kept)
        if (_index.Changes == changesBefore)
            _index.Replace(location.PhysicalPath, found);
        else
            _index.Add(found);
        _index.SetWalked(location.PhysicalPath, walked: true);
        return [.. found.Where(file => PathService.IsSettingsFile(file.Name))];
    }

    // ---- Keeping the index in step with what the operations change on disk. Each is told while the operation still holds the lock
    // ---- (EntryLocks, or the archived folder's gate), right after the change.

    /// <summary>
    /// What is at and below the path changed (copied there, unzipped there, put back after a failure, or gone): it is looked through again.
    /// Costs a walk of it, as part of the operation that changed it.
    /// </summary>
    public void TreeChanged(string physicalPath)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        EntriesChanged?.Invoke(path);
        Reindex(path);
    }

    /// <summary>The configurations' part of <see cref="TreeChanged"/>: what is at and below the (normalized) path is looked through again.</summary>
    private void Reindex(string path)
    {
        ForgetCachedBelow(path);
        if (!_index.Knows(path))
            return;
        try
        {
            _index.Replace(path, Directory.Exists(path) ? ConfigIndex.Walk(path, isLocationRoot: false) : []);
            SettingsChanged();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What is in it can't be known for certain any more: its location is looked at on disk until the next rescan
            logger.LogWarning(e, "Could not look through {path} for its configurations", path);
            if (locations.LocationOf(path) is { } location)
                _index.SetWalked(location.PhysicalPath, walked: false);
        }
    }

    /// <summary>The directory was renamed or moved (to a path in the same location, or another one), and nothing else changed.</summary>
    public void TreeMoved(string fromPhysicalPath, string toPhysicalPath)
    {
        string from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fromPhysicalPath));
        string to = Path.TrimEndingDirectorySeparator(Path.GetFullPath(toPhysicalPath));
        ForgetCachedBelow(from);
        ForgetCachedBelow(to);
        EntriesMoved?.Invoke(from, to);
        if (_index.Knows(from) && _index.Knows(to))
            _index.Move(from, to);
        else
        {
            _index.Forget(from);
            Reindex(to);
        }
        SettingsChanged(); // (only now does the index have them where they are)
    }

    /// <summary>An archived folder's unzipped copy was mounted (as a location of its own): it is walked for the index.</summary>
    public void LocationMounted(EntryLocation location)
    {
        ForgetCachedBelow(location.PhysicalPath);
        EntriesChanged?.Invoke(location.PhysicalPath);
        _ = WalkLocation(location);
        SettingsChanged();
    }

    /// <summary>An archived folder's unzipped copy was unmounted: nothing is known of it any more.</summary>
    public void LocationUnmounted(EntryLocation location)
    {
        ForgetCachedBelow(location.PhysicalPath);
        EntriesChanged?.Invoke(location.PhysicalPath);
        _index.Forget(location.PhysicalPath);
        _index.SetWalked(location.PhysicalPath, walked: false);
        SettingsChanged();
    }

    private void ForgetCachedBelow(string path)
    {
        foreach (string directory in _cache.Keys)
            if (string.Equals(directory, path, StringComparison.OrdinalIgnoreCase)
                || directory.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                _ = _cache.TryRemove(directory, out _);
        SettingsChanged();
    }

    /// <summary>
    /// Brings the index in line with the disk (a background job): finds the files with settings added, changed or deleted on the server by hand.
    /// Waits for nothing. What the app changed while it walked was told to the index already, and is kept.
    /// </summary>
    public void Rescan()
    {
        foreach (EntryLocation location in locations.All)
        {
            HashSet<string> before = new(_index.In(location), StringComparer.OrdinalIgnoreCase);
            if (WalkLocation(location) is not { } found)
                continue;

            // Changed on disk since it was read: read again when it is asked for next
            Dictionary<string, FileInfo> files = found.ToDictionary(file => file.FullName, StringComparer.OrdinalIgnoreCase);
            foreach ((string directory, Cached cached) in _cache)
            {
                (Stamp? config, Stamp? perms) = (Stamp.Of(files.GetValueOrDefault(ConfigPathOf(directory))),
                    Stamp.Of(files.GetValueOrDefault(PermsPathOf(directory))));
                // (With neither it is of another location, or both were deleted: below)
                if ((config is not null || perms is not null) && (cached.Config != config || cached.Perms != perms))
                    _ = _cache.TryRemove(directory, out _);
            }
            // Deleted: what was read of it is forgotten too
            foreach (string gone in before.Except(found.Select(file => file.DirectoryName!), StringComparer.OrdinalIgnoreCase))
                ForgetCachedBelow(gone);
        }
        ReadAhead();
        SettingsChanged();
    }

    /// <summary>
    /// Reads the settings of every folder that aren't in memory yet, so that no request has to: the keywords are made of all of them
    /// (<see cref="Keywords.KeywordIndex"/>). Part of what looks through every folder anyway.
    /// </summary>
    private void ReadAhead()
    {
        // (What the index isn't sure of is looked at on disk each time in any case)
        foreach (string directory in _index.All.Where(_index.Knows))
            _ = Read(directory);
    }

    /// <summary>
    /// Replaces the folder's configuration file, in one step (what is read meanwhile is the old file or the new one, never half of it). The
    /// text is not checked here. If the one that is there still has the permissions in it, they get their file first. Throws
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> if it can't be written.
    /// </summary>
    public void WriteText(string physicalDirectory, string text)
    {
        if (PermsInOldConfig(physicalDirectory) is { } perms)
            WriteFile(physicalDirectory, PermsPathOf(physicalDirectory), perms);
        WriteFile(physicalDirectory, ConfigPathOf(physicalDirectory), text);
    }

    /// <summary>
    /// Replaces the file with the folder's permissions, as <see cref="WriteText"/> does its configuration. One that still has permissions in
    /// it, which would count instead, is then written without them.
    /// </summary>
    public void WritePermsText(string physicalDirectory, string text)
    {
        WriteFile(physicalDirectory, PermsPathOf(physicalDirectory), text);
        if (PermsInOldConfig(physicalDirectory) is not null && ReadText(physicalDirectory) is { } config)
            WriteFile(physicalDirectory, ConfigPathOf(physicalDirectory), config);
    }

    private void WriteFile(string physicalDirectory, string path, string text)
    {
        ReplaceFile(path, text);

        // (After the file is in place: a read that began before it may have read the old one)
        _ = Interlocked.Increment(ref _writes);
        _index.Add(Path.GetDirectoryName(path)!);
        // Also what was read of it under another path: an archived folder's unzipped copy has the configuration next to its archive
        foreach (string directory in _cache.Keys)
            if (string.Equals(locations.ConfigDirectoryOf(directory), Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase))
                _ = _cache.TryRemove(directory, out _);
        _ = _cache.TryRemove(Path.TrimEndingDirectorySeparator(physicalDirectory), out _);
        SettingsChanged();
    }

    /// <summary>Puts the text in place of the file, or of nothing, in one step.</summary>
    private void ReplaceFile(string path, string text)
    {
        // Written into the app's data of its location (the root or a bridge), where no listing shows it, and put in place of the file (same
        // volume, so it is a rename). File.Replace rather than a move over it: only it replaces a file on Windows that is being read (by a
        // reader that allows that, as ReadFile does), but it needs a file to replace, so a folder's first configuration is moved in.
        // (The temporary file goes where the file is: for an archived folder that is outside its unzipped copy, whose data is zipped)
        string temp = Path.Combine(locations.TempDirectoryFor(Path.GetDirectoryName(path)!, "config"), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        File.WriteAllText(temp, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        try
        {
            if (File.Exists(path))
                File.Replace(temp, path, destinationBackupFileName: null);
            else
                File.Move(temp, path);
        }
        finally
        {
            // Left behind only if it wasn't put in place
            File.Delete(temp);
        }
    }

    /// <summary>
    /// The text of a file with settings. While it is read, <see cref="WriteFile"/> may still replace it: the reading goes on with the old file.
    /// </summary>
    private static string ReadFile(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
