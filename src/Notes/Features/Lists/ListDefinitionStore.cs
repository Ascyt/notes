using System.Collections.Concurrent;
using Notes.Features.Configuration;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Lists;

/// <summary>
/// What the directories say about being lists. A definition is read once and kept until any settings change (<see
/// cref="FolderConfigStore.SettingsVersion"/>); that a directory has none is known without a look at the disk.
/// </summary>
public sealed class ListDefinitionStore(FolderConfigStore configs, ListDefinitionReader reader, ListTexts texts, ILogger<ListDefinitionStore> logger)
{
    /// <summary>What was read while the settings had a version, by the path of the file.</summary>
    private sealed record Known(long Version, ConcurrentDictionary<string, ListDefinitionState> States);

    private volatile Known _known = new(-1, []);

    public ListDefinitionState Get(string physicalDirectory)
    {
        if (!configs.MayHaveListDefinition(physicalDirectory))
            return ListDefinitionState.Missing;

        // (The version is looked at before the file: what is read while it is being replaced is only kept for the version before)
        long version = configs.SettingsVersion;
        string path = configs.ListDefinitionPathOf(physicalDirectory);
        // Where it isn't known whether there is one, it may have changed without the app being told
        if (!configs.KnowsListDefinition(physicalDirectory))
            return Read(path);

        Known known = _known;
        if (known.Version != version)
            _known = known = new Known(version, new(StringComparer.OrdinalIgnoreCase));
        return known.States.GetOrAdd(path, Read);
    }

    /// <summary>The definition that counts for the file, or that would if it were there: only the Markdown files of a list are its items.</summary>
    public ListDefinition? ForItem(string physicalPath)
        => MarkdownTitles.IsMarkdown(physicalPath) && Path.GetDirectoryName(physicalPath) is { } directory ? Get(directory).Definition : null;

    /// <summary>The text of the definition as it is on disk, or null if there is none.</summary>
    public string? ReadText(string physicalDirectory)
    {
        string path = configs.ListDefinitionPathOf(physicalDirectory);
        return File.Exists(path) ? FolderConfigStore.ReadOwnFile(path) : null;
    }

    private ListDefinitionState Read(string path)
    {
        string text;
        try
        {
            if (!File.Exists(path))
                return ListDefinitionState.Missing;
            text = FolderConfigStore.ReadOwnFile(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read {path}", path);
            return new ListDefinitionState(null, [texts.CantBeRead]);
        }

        ParseResult<ListDefinition> read = reader.Read(text);
        if (!read.IsValid)
            logger.LogWarning("{path} is invalid, so its directory is shown as an ordinary one:\n{errors}", path, string.Join('\n', read.Errors));
        return new ListDefinitionState(read.Value, read.Errors);
    }
}
