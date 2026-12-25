using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;

namespace Notes.Features.Configuration;

/// <summary>
/// Reads and writes the files with the settings of each folder, its configuration (<see cref="OwnFile.Configuration"/>), its permissions
/// (<see cref="OwnFile.Permissions"/>) and its keywords (<see cref="OwnFile.Keywords"/>), and keeps their file entries in step with the files of the folder. The parsed files are
/// cached for as long as they don't change on disk. The files themselves are read and written by the <see cref="OwnFileStore"/>.
/// </summary>
/// <remarks>
/// Whoever changes the files of a folder tells the store (<see cref="FileAdded"/>, <see cref="FileRenamed"/>, <see cref="FileRemoved"/>) while
/// still holding the lock of the folder or of its configuration (<see cref="EntryLocks"/>), and so does everything that writes any of them (the path of the
/// configuration stands for all). The store takes no lock itself.
/// A file that is from an older version of the format (see <see cref="ConfigMigrator"/>) is always read as the current one: what the store
/// gives out is brought up to date, in memory. What is on disk is brought up to date by <see cref="MigrateAll"/> when the app starts, and by
/// any write (reads don't write: they don't hold the lock). A configuration from before the permissions (or the keywords) had a file of their own
/// has them in it: they count instead of those in a file next to it, until a write moves them there (the new file first, so that the folder is
/// never without them).
/// </remarks>
public sealed partial class FolderConfigStore(EntryLocations locations, OwnFileStore files, FolderSettingsReader reader,
    ILogger<FolderConfigStore> logger, ConfigTexts? texts = null, RequestLookups? lookups = null, IEnumerable<OwnFileFormat>? otherFormats = null)
{
    /// <summary>By what a file that changed on disk is told apart from the one that was read; null where there is none.</summary>
    private sealed record Stamp(DateTime LastWriteUtc, long Length)
    {
        public static Stamp? Of(FileInfo? file) => file is { Exists: true } ? new Stamp(file.LastWriteTimeUtc, file.Length) : null;
    }

    private sealed record Cached(Stamp? Config, Stamp? Perms, Stamp? Keywords, FolderConfigState State);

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

    /// <summary>The file with the keywords of the directory, next to <see cref="ConfigPathOf"/>.</summary>
    public string KeywordsPathOf(string physicalDirectory)
        => files.PathOf(physicalDirectory, OwnFile.Keywords);

    /// <summary>All of these files of the directory, whether they are there or not: what changes with the files in it (for the history).</summary>
    public string[] SettingsPathsOf(string physicalDirectory)
        => [ConfigPathOf(physicalDirectory), PermsPathOf(physicalDirectory), KeywordsPathOf(physicalDirectory)];

    /// <summary>
    /// What the folder's files with settings say: nothing if there is none, otherwise what is in them, or why that can't be used. Inside a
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
        FileInfo keywords = new(KeywordsPathOf(physicalDirectory));
        (Stamp? configStamp, Stamp? permsStamp, Stamp? keywordsStamp) = (Stamp.Of(config), Stamp.Of(perms), Stamp.Of(keywords));
        if (configStamp is null && permsStamp is null && keywordsStamp is null)
        {
            _ = _cache.TryRemove(physicalDirectory, out _);
            return FolderConfigState.Missing;
        }

        if (_cache.TryGetValue(physicalDirectory, out Cached? cached) && cached.Config == configStamp && cached.Perms == permsStamp
            && cached.Keywords == keywordsStamp)
            return cached.State;

        // A write between looking at the files and reading them could leave what was read cached as what the new ones say (which may have the
        // same time and length), or the two from different times: only what no write overtook is kept
        long writesBefore = Interlocked.Read(ref _writes);
        FolderConfigState loaded = Load(config, perms, keywords, physicalDirectory);
        if (Interlocked.Read(ref _writes) == writesBefore)
            _cache[physicalDirectory] = new Cached(configStamp, permsStamp, keywordsStamp, loaded);
        return loaded;
    }

    private FolderConfigState Load(FileInfo config, FileInfo perms, FileInfo keywords, string physicalDirectory)
    {
        string? permsText;
        string? configText;
        try
        {
            // (The configuration first: a write that moves something out of an old one writes that first, so once it is the new one it is there)
            configText = config.Exists ? OwnFileStore.Read(config.FullName) : null;
            permsText = File.Exists(perms.FullName) ? OwnFileStore.Read(perms.FullName) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read the settings of {directory}", physicalDirectory);
            return new FolderConfigState(null, [(texts ?? ConfigTexts.Default).CantBeRead]);
        }

        // (On its own: keywords that can't be read close nothing)
        string? keywordsText = null;
        string? whyNoKeywords = null;
        try
        {
            keywordsText = File.Exists(keywords.FullName) ? OwnFileStore.Read(keywords.FullName) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read the keywords of {directory}", physicalDirectory);
            whyNoKeywords = (texts ?? ConfigTexts.Default).CantBeRead;
        }
        FolderConfigState state = Parse(configText, permsText, physicalDirectory, keywordsText);
        return whyNoKeywords is null ? state : state with { KeywordsErrors = [whyNoKeywords] };
    }

    /// <summary>What the texts of the files say (null for one that isn't there), also of those that aren't on the disk (in an archive).</summary>
    internal FolderConfigState Parse(string? configText, string? permsText, string physicalDirectory, string? keywordsText = null)
    {
        if (configText is null && permsText is null && keywordsText is null)
            return FolderConfigState.Missing;

        FolderConfigState state = reader.Read(configText, permsText, keywordsText);
        if (state.IsInvalid)
            logger.LogWarning("The configuration of {directory} is invalid, so only admins have access there:\n{errors}", physicalDirectory,
                string.Join('\n', state.Errors));
        if (state.PermsErrors.Count > 0)
            logger.LogWarning("The permissions of {directory} are invalid, so only admins have access there:\n{errors}", physicalDirectory,
                string.Join('\n', state.PermsErrors));
        if (state.KeywordsErrors.Count > 0)
            logger.LogWarning("The keywords of {directory} are invalid, so it has none:\n{errors}", physicalDirectory,
                string.Join('\n', state.KeywordsErrors));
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
    public string? ReadPermsText(string physicalDirectory) => ReadSplitOff(physicalDirectory, OwnFile.Permissions);

    /// <summary>The text of the folder's keywords, as <see cref="ReadPermsText"/> gives that of its permissions.</summary>
    public string? ReadKeywordsText(string physicalDirectory) => ReadSplitOff(physicalDirectory, OwnFile.Keywords);

    private string? ReadSplitOff(string physicalDirectory, OwnFile file)
        => InOldConfig(physicalDirectory).GetValueOrDefault(file)
            ?? (files.ReadText(physicalDirectory, file) is { } text ? reader.MigratorOf(file)!.Migrate(text).Text : null);

    /// <summary>
    /// What the folder's configuration on disk still has in it that belongs into other files, as the texts of these in the current versions of
    /// their formats (each was split off in the version of that time).
    /// </summary>
    private Dictionary<OwnFile, string> InOldConfig(string physicalDirectory)
        => files.ReadText(physicalDirectory, OwnFile.Configuration) is { } text
            ? reader.ConfigMigrator.Migrate(text).SplitOff.ToDictionary(moved => moved.Key, moved => reader.MigratorOf(moved.Key)!.Migrate(moved.Value).Text)
            : [];

    /// <summary>
    /// Replaces the folder's configuration file, in one step (what is read meanwhile is the old file or the new one, never half of it). The
    /// text is not checked here. What the one that is there still has in it that belongs into other files is written there first. Throws
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> if it can't be written.
    /// </summary>
    public void WriteText(string physicalDirectory, string text)
    {
        foreach ((OwnFile file, string moved) in InOldConfig(physicalDirectory))
            WriteFile(physicalDirectory, file, moved);
        WriteFile(physicalDirectory, OwnFile.Configuration, text);
    }

    /// <summary>
    /// Replaces the file with the folder's permissions, as <see cref="WriteText"/> does its configuration. One that still has permissions in
    /// it, which would count instead, is then written without them.
    /// </summary>
    public void WritePermsText(string physicalDirectory, string text) => WriteSplitOff(physicalDirectory, OwnFile.Permissions, text);

    /// <summary>Replaces the file with the folder's keywords, as <see cref="WritePermsText"/> does that with its permissions.</summary>
    public void WriteKeywordsText(string physicalDirectory, string text) => WriteSplitOff(physicalDirectory, OwnFile.Keywords, text);

    private void WriteSplitOff(string physicalDirectory, OwnFile file, string text)
    {
        Dictionary<OwnFile, string> inOldConfig = InOldConfig(physicalDirectory);
        foreach ((OwnFile other, string moved) in inOldConfig)
            if (other != file)
                WriteFile(physicalDirectory, other, moved);
        WriteFile(physicalDirectory, file, text);
        if (inOldConfig.Count > 0 && ReadText(physicalDirectory) is { } config)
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
