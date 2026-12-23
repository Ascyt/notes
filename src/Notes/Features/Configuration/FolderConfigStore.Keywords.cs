using Notes.Features.Keywords;

namespace Notes.Features.Configuration;

// What the app does for the keywords by itself (docs/administration/keywords.md, The empty lists; Copying, moving, archiving)
public sealed partial class FolderConfigStore
{
    /// <summary>Whether a <c>keywordDefault</c> somewhere above the directory is for everything below it.</summary>
    public bool IsBelowRecursiveKeywordDefault(string physicalDirectory)
    {
        for (string? above = locations.ParentOf(physicalDirectory); above is not null; above = locations.ParentOf(above))
            if (Get(above).Config?.Keywords.Default is { Recursive: true })
                return true;
        return false;
    }

    /// <summary>
    /// The configuration of the directory (its text) with an empty list of keywords for each file that has none, if a <c>keywordDefault</c>
    /// reaches them, and without the empty ones if none does.
    /// </summary>
    /// <param name="own">The <c>keywordDefault</c> in the text.</param>
    public string WithEmptyKeywordLists(string physicalDirectory, string text, KeywordDefault? own)
        => ConfigText.SetEmptyKeywordLists(text, own is not null || IsBelowRecursiveKeywordDefault(physicalDirectory)) ?? text;

    /// <summary>Does <see cref="WithEmptyKeywordLists"/> to the configuration on disk, if there is one that is valid.</summary>
    public void KeepEmptyKeywordLists(string physicalDirectory)
    {
        if (Get(physicalDirectory).Config is { } config)
            Update(physicalDirectory, "keep the empty lists of keywords of", text => WithEmptyKeywordLists(physicalDirectory, text, config.Keywords.Default));
    }

    /// <summary>
    /// The keywords of an entry, as they are written, to be given to it where it was moved to (<see cref="KeywordsCarried"/>). Null if it has
    /// none.
    /// </summary>
    /// <param name="file">The name of the file in the directory, or null for the directory itself.</param>
    public string? KeywordsToCarry(string physicalDirectory, string? file)
    {
        // (Asked in memory first: hardly any entry has some)
        if (KeywordsOf(physicalDirectory, file).Count == 0)
            return null;
        try
        {
            return ReadText(physicalDirectory) is { } text && (file is null ? text : ConfigText.GetFileBody(text, file)) is { } entry
                ? ConfigText.GetProperty(entry, KeywordsParser.KeywordsKey) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read the keywords in {directory}", physicalDirectory);
            return null;
        }
    }

    /// <summary>Gives an entry that was moved the keywords it had, unless its configuration came along with them.</summary>
    /// <returns>Whether it has some now.</returns>
    public bool KeywordsCarried(string physicalDirectory, string? file, string keywords)
    {
        if (file is null && KeywordsOf(physicalDirectory, file).Count > 0)
            return true;
        if (!EnsureExists(physicalDirectory))
            return false;
        Update(physicalDirectory, "carry the keywords of", text => file is null
            ? ConfigText.SetProperty(text, KeywordsParser.KeywordsKey, keywords.Replace("\n", "\n    "))
            : ConfigText.SetFileProperty(text, file, KeywordsParser.KeywordsKey, keywords));
        return KeywordsOf(physicalDirectory, file).Count > 0;
    }

    private IReadOnlyList<Keyword> KeywordsOf(string physicalDirectory, string? file)
        => (file is null ? Get(physicalDirectory).Config?.Keywords.Own : Get(physicalDirectory).Config?.FindFile(file)?.Keywords) ?? [];
}
