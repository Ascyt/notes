using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;
using Notes.Features.OwnFiles;

namespace Notes.Tests.Common;

/// <summary>Makes and looks at files and directories of a notes directory, by virtual path ("a/b.md").</summary>
/// <param name="configsChanged">
/// Told after a configuration file was written here: the app finds those changed by hand only in the background, and is told at once instead.
/// </param>
/// <param name="markdownChanged">Told after a markdown file was written here, for its title, which the app also finds only in the background.</param>
public sealed class NotesTree(string root, Action? configsChanged = null, Action? markdownChanged = null)
{
    public string Root { get; } = root;

    public string Physical(string virtualPath)
        => virtualPath == "" ? Root : Path.Combine(Root, virtualPath.Replace('/', Path.DirectorySeparatorChar));

    public string File(string virtualPath, string contents = "")
    {
        string physical = Physical(virtualPath);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(physical)!);
        System.IO.File.WriteAllText(physical, contents);
        if (OwnFile.IsOwnFile(Path.GetFileName(physical)))
            configsChanged?.Invoke();
        else if (physical.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            markdownChanged?.Invoke();
        return physical;
    }

    public string File(string virtualPath, byte[] contents)
    {
        string physical = Physical(virtualPath);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(physical)!);
        System.IO.File.WriteAllBytes(physical, contents);
        return physical;
    }

    public string Dir(string virtualPath)
        => Directory.CreateDirectory(Physical(virtualPath)).FullName;

    /// <summary>
    /// Writes the files with the settings of the directory (see <see cref="Cfg"/> to make the text). The permissions in a text of the current
    /// version go into their own file, so a test can say both in one. Any other text becomes the configuration as it is.
    /// </summary>
    public void Config(string directoryVirtualPath, string text)
    {
        if (Regex.IsMatch(text, $"\"version\":\\s*\"{Regex.Escape(Cfg.Version)}\"") && text.Contains("\"perms\"", StringComparison.Ordinal)
            && ConfigText.SplitOffPerms(text, PermsVersions.Current) is { } perms && ConfigText.RemovePerms(text) is { } config)
        {
            Perms(directoryVirtualPath, perms);
            text = config;
        }
        WriteSettings(directoryVirtualPath, ".config.json", text);
    }

    /// <summary>Writes the permissions of the directory as they are.</summary>
    public void Perms(string directoryVirtualPath, string text) => WriteSettings(directoryVirtualPath, ".perms.json", text);

    /// <summary>Writes the keywords of the directory as they are (see <see cref="Cfg.Keywords"/> to make the text).</summary>
    public void Keywords(string directoryVirtualPath, string text) => WriteSettings(directoryVirtualPath, ".keywords.json", text);

    private void WriteSettings(string directoryVirtualPath, string fileName, string text)
    {
        string physical = Path.Combine(Dir(directoryVirtualPath), fileName);
        System.IO.File.WriteAllText(physical, text);
        // The app caches a configuration for as long as its time and length stay the same. The file system's clock may not have moved since
        // the last write (a test that changes the permissions right after a request), so every write gets a time of its own.
        System.IO.File.SetLastWriteTimeUtc(physical, DateTime.UtcNow.AddMilliseconds(Interlocked.Increment(ref _configWrites)));
        configsChanged?.Invoke();
    }

    private static long _configWrites;

    public string? ReadConfig(string directoryVirtualPath) => ReadSettings(directoryVirtualPath, ".config.json");

    public string? ReadPerms(string directoryVirtualPath) => ReadSettings(directoryVirtualPath, ".perms.json");

    public string? ReadKeywords(string directoryVirtualPath) => ReadSettings(directoryVirtualPath, ".keywords.json");

    private string? ReadSettings(string directoryVirtualPath, string fileName)
    {
        string physical = Path.Combine(Physical(directoryVirtualPath), fileName);
        return System.IO.File.Exists(physical) ? ReadShared(physical) : null;
    }

    public string Read(string virtualPath) => ReadShared(Physical(virtualPath));

    // Tests read while the app puts a new version in place of the file. File.ReadAllText would hinder that, and on Windows the file is missing
    // or can't be opened for a moment meanwhile, so it is tried again.
    private static string ReadShared(string physicalPath)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using FileStream file = new(physicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using StreamReader reader = new(file);
                return reader.ReadToEnd();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 10)
            {
                Thread.Sleep(20);
            }
        }
    }

    public bool Exists(string virtualPath) => Path.Exists(Physical(virtualPath));

    public bool IsFile(string virtualPath) => System.IO.File.Exists(Physical(virtualPath));

    public bool IsDirectory(string virtualPath) => Directory.Exists(Physical(virtualPath));

    /// <summary>Everything inside the directory (virtual paths, sorted), the reserved folder "_" left out unless asked for.</summary>
    public IReadOnlyList<string> List(string directoryVirtualPath = "", bool includeReserved = false)
        => Directory.EnumerateFileSystemEntries(Physical(directoryVirtualPath), "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Root, path).Replace('\\', '/'))
            .Where(path => includeReserved || !(path == "_" || path.StartsWith("_/", StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>A snapshot of everything (names and contents), to check that an operation changed nothing.</summary>
    public string Snapshot()
        => string.Join('\n', List().Select(path => System.IO.File.Exists(Physical(path)) ? path + "=" + Read(path) : path + "/"));
}

/// <summary>
/// Writes configurations (docs/administration/configuration.md) for the tests, with the permissions in them, which
/// <see cref="NotesTree.Config"/> takes apart.
/// </summary>
public static class Cfg
{
    /// <summary>The version the configurations are written with: the app's own.</summary>
    public static string Version { get; } = Notes.Features.Configuration.Migrations.ConfigVersions.Current.ToString();

    /// <summary>The same of the permissions.</summary>
    public static string PermsVersion { get; } = PermsVersions.Current.ToString();

    /// <summary>The text of a <c>.keywords.json</c>.</summary>
    /// <param name="settings">Its properties besides <c>files</c>, as JSON without the braces.</param>
    /// <param name="files">Files, each with what is in its list.</param>
    public static string Keywords(string settings = "", params (string Name, string Keywords)[] files)
        => $$"""
            { "version": "{{KeywordsVersions.Current}}", {{(settings == "" ? "" : settings + ", ")}}"files": [
              {{string.Join(",\n  ", files.Select(file => $"{{ \"name\": \"{file.Name}\", \"keywords\": [{file.Keywords}] }}"))}}
            ] }
            """;

    /// <summary>A <c>perms</c> block.</summary>
    public static JsonObject Perms(bool inherit = true, string[]? rwAllow = null, string[]? rwReadOnly = null, string[]? rwDeny = null,
        string[]? cdAllow = null, string[]? cdCreateOnly = null, string[]? cdDeny = null, string[]? historyAllow = null, string[]? historyExistingOnly = null, string[]? historyDeny = null,
        string[]? listedAllow = null, string[]? listedDeny = null, string[]? configAllow = null, string[]? configReadonly = null,
        string[]? configDeny = null, string[]? keywordsAllow = null, string[]? keywordsReadonly = null, string[]? keywordsDeny = null)
    {
        JsonObject perms = new() { ["inherit"] = inherit };
        void Add(string key, string[]? list)
        {
            if (list is not null)
                perms[key] = new JsonArray([..list.Select(principal => (JsonNode)principal)]);
        }

        Add("rwAllow", rwAllow);
        Add("rwReadOnly", rwReadOnly);
        Add("rwDeny", rwDeny);
        Add("cdAllow", cdAllow);
        Add("cdCreateOnly", cdCreateOnly);
        Add("cdDeny", cdDeny);
        Add("historyAllow", historyAllow);
        Add("historyExistingOnly", historyExistingOnly);
        Add("historyDeny", historyDeny);
        Add("listedAllow", listedAllow);
        Add("listedDeny", listedDeny);
        Add("configAllow", configAllow);
        Add("configReadonly", configReadonly);
        Add("configDeny", configDeny);
        Add("keywordsAllow", keywordsAllow);
        Add("keywordsReadonly", keywordsReadonly);
        Add("keywordsDeny", keywordsDeny);
        return perms;
    }

    /// <summary>What is left of such a configuration without the permissions in it, as it is posted to <c>?config</c>.</summary>
    public static string WithoutPerms(string config) => ConfigText.RemovePerms(config)!;

    /// <summary>The text of a <c>.perms.json</c>.</summary>
    public static string PermsText(JsonObject perms, params (string Name, JsonObject Perms)[] files)
        => ConfigText.SplitOffPerms(Folder(perms, files), PermsVersions.Current)!;

    /// <summary>The configuration of a folder without any permissions (so it has those of the folder above), as it is posted to <c>?config</c>.</summary>
    public static string Folder(bool gitignore = false) => ConfigText.RemovePerms(Folder(gitignore, Perms()))!;

    /// <summary>The configuration of a folder, with its own permissions and those of some of its files. The folder is kept in the history.</summary>
    public static string Folder(JsonObject perms, params (string Name, JsonObject Perms)[] files)
        => Folder(gitignore: false, perms, files);

    /// <summary>The configuration of a folder, which <paramref name="gitignore"/> may leave out of the history.</summary>
    public static string Folder(bool gitignore, JsonObject perms, params (string Name, JsonObject Perms)[] files)
        => new JsonObject
        {
            ["version"] = Version,
            ["perms"] = perms,
            ["gitignore"] = gitignore,
            ["archive"] = new JsonObject { ["enabled"] = false },
            ["files"] = new JsonArray([..files.Select(file => (JsonNode)new JsonObject { ["name"] = file.Name, ["perms"] = file.Perms })])
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
}
