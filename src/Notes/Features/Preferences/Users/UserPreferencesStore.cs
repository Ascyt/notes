using System.Collections.Concurrent;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences.Users;

/// <summary>What a user's preferences are.</summary>
/// <param name="Preferences">What they set; <see cref="UserPreferences.None"/> if there is no file, null if the file is there but not valid.</param>
/// <param name="Errors">Why the file can't be used; empty if it is valid or there is none.</param>
public sealed record UserPreferencesState(UserPreferences? Preferences, IReadOnlyList<string> Errors)
{
    public static UserPreferencesState Missing { get; } = new(UserPreferences.None, []);

    /// <summary>
    /// The preferences that count: none of an invalid file (docs/preferences/layers.md, A user's preferences), and hardly any while they are
    /// disabled (<see cref="UserPreferences.Counting"/>).
    /// </summary>
    public UserPreferences Counting => Preferences?.Counting ?? UserPreferences.None;
}

/// <summary>
/// Every user's preferences (<c>_/users/&lt;id&gt;/preferences.json</c> in the data of the root), kept in memory: read when the app starts
/// (<see cref="LoadAll"/>), changed by what the app writes, and read again where the file changed on the server by hand once the rescan (a
/// background job, <see cref="Rescan"/>) found it. A request never looks at the disk for them.
/// </summary>
public sealed class UserPreferencesStore(EntryLocations locations, Config config, PreferencesTexts texts, ILogger<UserPreferencesStore> logger)
{
    public const string FileName = "preferences.json";

    private sealed record Loaded(UserPreferencesState State, DateTime LastWriteUtc, long Length);

    /// <summary>By the name of the user's folder (<see cref="UserFolders.NameOf"/>).</summary>
    private readonly ConcurrentDictionary<string, Loaded> _users = new(StringComparer.Ordinal);

    /// <summary>One at a time per user, so that two changes don't lose one of them.</summary>
    private readonly ConcurrentDictionary<string, object> _writing = new(StringComparer.Ordinal);

    /// <summary>The folder of all users' preferences.</summary>
    private string UsersDirectory => Path.Combine(locations.Root.DataDirectory, "users");

    /// <summary>What the user's preferences are now.</summary>
    public UserPreferencesState Get(string userId)
        => _users.TryGetValue(UserFolders.NameOf(userId), out Loaded? loaded) ? loaded.State : UserPreferencesState.Missing;

    /// <summary>The text of the user's preferences file, or null if there is none.</summary>
    public string? ReadText(string userId)
    {
        string path = FileOf(UserFolders.NameOf(userId));
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    }

    /// <summary>Reads every user's preferences again (at the start, and in a soft restart).</summary>
    public void LoadAll()
    {
        HashSet<string> found = new(StringComparer.Ordinal);
        if (Directory.Exists(UsersDirectory))
            foreach (DirectoryInfo user in new DirectoryInfo(UsersDirectory).EnumerateDirectories())
            {
                FileInfo file = new(Path.Combine(user.FullName, FileName));
                if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                _ = found.Add(user.Name);
                // (Loading writes an older file again)
                lock (_writing.GetOrAdd(user.Name, _ => new object()))
                    _users[user.Name] = Load(file);
            }

        foreach (string gone in _users.Keys.Where(name => !found.Contains(name)))
            _ = _users.TryRemove(gone, out _);
    }

    /// <summary>
    /// Reads again what changed on disk since it was read (by its time and length), and forgets what is gone: what was changed on the server by
    /// hand counts from now on.
    /// </summary>
    public void Rescan()
    {
        HashSet<string> found = new(StringComparer.Ordinal);
        if (Directory.Exists(UsersDirectory))
            foreach (DirectoryInfo user in new DirectoryInfo(UsersDirectory).EnumerateDirectories())
            {
                FileInfo file = new(Path.Combine(user.FullName, FileName));
                if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                _ = found.Add(user.Name);
                lock (_writing.GetOrAdd(user.Name, _ => new object()))
                {
                    if (!_users.TryGetValue(user.Name, out Loaded? known) || known.LastWriteUtc != file.LastWriteTimeUtc
                        || known.Length != file.Length)
                        _users[user.Name] = Load(file);
                }
            }

        foreach (string gone in _users.Keys.Where(name => !found.Contains(name)))
            lock (_writing.GetOrAdd(gone, _ => new object()))
                if (!File.Exists(FileOf(gone)))
                    _ = _users.TryRemove(gone, out _);
    }

    /// <summary>
    /// Saves the text as the user's preferences, as it is (with its comments, and up to date), if it is valid; otherwise nothing changes. Returns what is wrong
    /// with it, which is empty if it was saved.
    /// </summary>
    /// <param name="check">What else is wrong with the preferences once they are read, which keeps them from being saved too.</param>
    public IReadOnlyList<string> SaveText(string userId, string text, Func<UserPreferences, IReadOnlyList<string>>? check = null)
    {
        text = UserPreferencesMigration.Migrate(text);
        ParseResult<UserPreferences> parsed = UserPreferencesParser.Parse(text, texts, config.Limits.MaxPathBytes);
        if (!parsed.IsValid)
            return parsed.Errors;
        if (check?.Invoke(parsed.Value!) is { Count: > 0 } problems)
            return problems;

        string name = UserFolders.NameOf(userId);
        lock (_writing.GetOrAdd(name, _ => new object()))
            Write(name, text, parsed.Value!);
        return [];
    }

    /// <summary>
    /// Enables or disables the user's preferences, and changes nothing else of their file, comments included. Returns why nothing was saved,
    /// which is empty if it was.
    /// </summary>
    public IReadOnlyList<string> SetEnabled(string userId, bool enabled)
    {
        string name = UserFolders.NameOf(userId);
        lock (_writing.GetOrAdd(name, _ => new object()))
        {
            string text = UserPreferencesMigration.Migrate(ReadText(userId) ?? UserPreferencesText.Of(UserPreferences.None));
            string? changed = ConfigText.SetProperty(text, UserPreferencesParser.EnabledKey, enabled ? "true" : "false");
            // (Checked before too: a file that isn't valid is only changed where it can be seen what is wrong with it)
            if (changed is null || !UserPreferencesParser.Parse(text, texts, config.Limits.MaxPathBytes).IsValid)
                return [texts.SavedIsInvalid];
            ParseResult<UserPreferences> parsed = UserPreferencesParser.Parse(changed, texts, config.Limits.MaxPathBytes);
            if (!parsed.IsValid)
                return parsed.Errors;
            Write(name, changed, parsed.Value!);
            return [];
        }
    }

    /// <summary>
    /// Sets the user's options for the path ("" for the root) to the block, or removes them for <c>{}</c>, keeping everything else. Returns why
    /// nothing was saved, as <see cref="Change"/>.
    /// </summary>
    public IReadOnlyList<string> SetEntry(string userId, string path, OptionsBlock options) => ChangeEntry(userId, path, _ => options);

    /// <summary>
    /// The same for a block that is made from the one that is there (<see cref="OptionsBlock.Empty"/> for none), which nothing else changes
    /// meanwhile.
    /// </summary>
    public IReadOnlyList<string> ChangeEntry(string userId, string path, Func<OptionsBlock, OptionsBlock> change)
        => Change(userId, preferences => UserPreferencesText.WithEntry(preferences, path, change(preferences.OptionsOf(path) ?? OptionsBlock.Empty)));

    /// <summary>
    /// Saves what is made of the user's preferences, which nothing else changes meanwhile. Returns why nothing was saved, which is empty if it
    /// was: their file is invalid (what is in it would be lost), or it would be by this, as it has too much in it.
    /// </summary>
    public IReadOnlyList<string> Change(string userId, Func<UserPreferences, UserPreferences> change)
    {
        string name = UserFolders.NameOf(userId);
        lock (_writing.GetOrAdd(name, _ => new object()))
        {
            UserPreferencesState state = _users.TryGetValue(name, out Loaded? loaded) ? loaded.State : UserPreferencesState.Missing;
            if (state.Preferences is not { } preferences)
                return [texts.SavedIsInvalid];
            string text = UserPreferencesText.Of(change(preferences));
            // As it will be read with the next start: none of a file that isn't valid counts
            ParseResult<UserPreferences> parsed = UserPreferencesParser.Parse(text, texts, config.Limits.MaxPathBytes);
            if (!parsed.IsValid)
                return parsed.Errors;
            Write(name, text, parsed.Value!);
            return [];
        }
    }

    private string FileOf(string userFolder) => Path.Combine(UsersDirectory, userFolder, FileName);

    /// <summary>Writes the file whole and keeps what it holds.</summary>
    private void Write(string userFolder, string text, UserPreferences preferences)
    {
        string path = FileOf(userFolder);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WriteWhole(path, text);
        FileInfo written = new(path);
        _users[userFolder] = new Loaded(new UserPreferencesState(preferences, []), written.LastWriteTimeUtc, written.Length);
    }

    /// <summary>Through a temporary file, so that the file is never half written.</summary>
    private static void WriteWhole(string path, string text)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, text, new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Reads the file, and writes it again if it was of an older version. Called under the user's lock of <see cref="_writing"/>.</summary>
    private Loaded Load(FileInfo file)
    {
        string text;
        try
        {
            text = File.ReadAllText(file.FullName, Encoding.UTF8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read {path}", file.FullName);
            return new Loaded(new UserPreferencesState(null, [texts.SavedIsInvalid]), file.LastWriteTimeUtc, file.Length);
        }

        string migrated = UserPreferencesMigration.Migrate(text);
        ParseResult<UserPreferences> parsed = UserPreferencesParser.Parse(migrated, texts, config.Limits.MaxPathBytes);
        if (parsed.IsValid && migrated != text)
            WriteMigrated(file, migrated);
        if (!parsed.IsValid)
            logger.LogWarning("The preferences in {path} are invalid, so none of them count:\n{errors}", file.FullName, parsed.ErrorText);
        return new Loaded(new UserPreferencesState(parsed.Value, parsed.Errors), file.LastWriteTimeUtc, file.Length);
    }

    // What is in memory is up to date either way: where it can't be written, it is migrated again with the next start
    private void WriteMigrated(FileInfo file, string text)
    {
        try
        {
            WriteWhole(file.FullName, text);
            file.Refresh();
            logger.LogInformation("Brought {path} up to version {version}", file.FullName, UserPreferencesParser.CurrentVersion);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not write {path} up to date", file.FullName);
        }
    }
}
