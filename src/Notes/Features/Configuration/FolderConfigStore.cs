using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;

namespace Notes.Features.Configuration;

/// <summary>
/// Reads and writes the two files with the settings of each folder, its configuration (<see cref="OwnFile.Configuration"/>) and its
/// permissions (<see cref="OwnFile.Permissions"/>), and keeps their file entries in step with the files of the folder. The parsed files are
/// cached for as long as they don't change on disk. The files themselves are read and written by the <see cref="OwnFileStore"/>.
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
public sealed partial class FolderConfigStore(EntryLocations locations, OwnFileStore files, FolderSettingsReader reader,
    ILogger<FolderConfigStore> logger, ConfigTexts? texts = null, RequestLookups? lookups = null, IEnumerable<OwnFileFormat>? otherFormats = null)
{
    /// <summary>By what a file that changed on disk is told apart from the one that was read; null where there is none.</summary>
    private sealed record Stamp(DateTime LastWriteUtc, long Length)
    {
        public static Stamp? Of(FileInfo? file) => file is { Exists: true } ? new Stamp(file.LastWriteTimeUtc, file.Length) : null;
    }

    private sealed record Cached(Stamp? Config, Stamp? Perms, FolderConfigState State);

    private readonly ConcurrentDictionary<string, Cached> _cache = new(StringComparer.OrdinalIgnoreCase);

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
        => files.PathOf(physicalDirectory, OwnFile.Configuration);

    /// <summary>The file with the permissions of the directory, next to <see cref="ConfigPathOf"/>.</summary>
    public string PermsPathOf(string physicalDirectory)
        => files.PathOf(physicalDirectory, OwnFile.Permissions);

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
    public long SettingsVersion => files.Version;

    /// <summary>The folders (physical) that have a file with settings, of the locations that could be walked.</summary>
    public IReadOnlyCollection<string> DirectoriesWithSettings() => files.Index.WithSettings;

    /// <summary>How many times the settings of a folder were looked at on disk (for the tests that check a request reads each once).</summary>
    public long DiskReads => Interlocked.Read(ref _diskReads);

    private long _diskReads;

    private FolderConfigState Read(string physicalDirectory)
    {
        string path = ConfigPathOf(physicalDirectory);
        string configDirectory = Path.GetDirectoryName(path)!;
        if (files.Index.Knows(configDirectory))
        {
            // Most folders have no configuration of their own, and those that have one are read once: until the app changes it (or the
            // rescan finds it changed on the server), what was read is what it says
            if (!files.Index.HasSettings(configDirectory))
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
            configText = config.Exists ? OwnFileStore.Read(config.FullName) : null;
            permsText = File.Exists(perms.FullName) ? OwnFileStore.Read(perms.FullName) : null;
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
        return File.Exists(path) ? reader.ConfigMigrator.Migrate(OwnFileStore.Read(path)).Text : null;
    }

    /// <summary>
    /// The text of the folder's permissions, as <see cref="ReadText"/> gives that of its configuration: of its file, or out of a
    /// configuration from before they had one. Null if there are none.
    /// </summary>
    public string? ReadPermsText(string physicalDirectory)
    {
        string path = PermsPathOf(physicalDirectory);
        return (PermsInOldConfig(physicalDirectory) ?? (File.Exists(path) ? OwnFileStore.Read(path) : null)) is { } text
            ? reader.PermsMigrator.Migrate(text).Text
            : null;
    }

    /// <summary>The permissions (the text of their file) that the folder's configuration on disk still has in it, or null if it hasn't.</summary>
    private string? PermsInOldConfig(string physicalDirectory)
    {
        string path = ConfigPathOf(physicalDirectory);
        return File.Exists(path) ? reader.ConfigMigrator.Migrate(OwnFileStore.Read(path)).Perms : null;
    }

    /// <summary>
    /// Replaces the folder's configuration file, in one step (what is read meanwhile is the old file or the new one, never half of it). The
    /// text is not checked here. If the one that is there still has the permissions in it, they get their file first. Throws
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> if it can't be written.
    /// </summary>
    public void WriteText(string physicalDirectory, string text)
    {
        if (PermsInOldConfig(physicalDirectory) is { } perms)
            WriteFile(physicalDirectory, OwnFile.Permissions, perms);
        WriteFile(physicalDirectory, OwnFile.Configuration, text);
    }

    /// <summary>
    /// Replaces the file with the folder's permissions, as <see cref="WriteText"/> does its configuration. One that still has permissions in
    /// it, which would count instead, is then written without them.
    /// </summary>
    public void WritePermsText(string physicalDirectory, string text)
    {
        WriteFile(physicalDirectory, OwnFile.Permissions, text);
        if (PermsInOldConfig(physicalDirectory) is not null && ReadText(physicalDirectory) is { } config)
            WriteFile(physicalDirectory, OwnFile.Configuration, config);
    }

    private void WriteFile(string physicalDirectory, OwnFile file, string text)
    {
        files.Write(physicalDirectory, file, text);

        // (After the file is in place: a read that began before it may have read the old one)
        _ = Interlocked.Increment(ref _writes);
        // Also what was read of it under another path: an archived folder's unzipped copy has the configuration next to its archive
        string configDirectory = locations.ConfigDirectoryOf(physicalDirectory);
        foreach (string directory in _cache.Keys)
            if (string.Equals(locations.ConfigDirectoryOf(directory), configDirectory, StringComparison.OrdinalIgnoreCase))
                _ = _cache.TryRemove(directory, out _);
        _ = _cache.TryRemove(Path.TrimEndingDirectorySeparator(physicalDirectory), out _);
        // (Told again: who looked between the writing and here may have been given what was read before)
        files.Changed();
    }
}
