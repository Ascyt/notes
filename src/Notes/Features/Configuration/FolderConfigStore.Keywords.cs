using Notes.Features.Keywords;

namespace Notes.Features.Configuration;

// The keywords of what is moved (docs/administration/keywords.md, Copying, moving, archiving)
public sealed partial class FolderConfigStore
{
    /// <summary>
    /// The keywords of an entry, as they are written, to be given to it where it was moved to (<see cref="KeywordsCarried"/>). Null if it has
    /// none.
    /// </summary>
    /// <param name="file">The name of the file in the directory, or null for the directory itself.</param>
    public string? KeywordsToCarry(string physicalDirectory, string? file)
    {
        // (Asked in memory first: hardly any entry has some)
        if (Get(physicalDirectory).Keywords.Of(file).Count == 0)
            return null;
        try
        {
            return ReadKeywordsText(physicalDirectory) is { } text ? ConfigText.GetKeywords(text, file) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read the keywords in {directory}", physicalDirectory);
            return null;
        }
    }

    /// <summary>
    /// Gives an entry that was moved the keywords it had, unless they came along. The directory it is in gets a <c>.keywords.json</c> for them if
    /// it has none.
    /// </summary>
    /// <returns>Whether it has some now.</returns>
    public bool KeywordsCarried(string physicalDirectory, string? file, string keywords)
    {
        if (Get(physicalDirectory).Keywords.Of(file).Count > 0)
            return true;
        try
        {
            string text = ReadKeywordsText(physicalDirectory) ?? ConfigText.DefaultKeywords(KeywordsVersions.Current);
            if (ConfigText.SetKeywords(text, file, keywords) is { } updated)
                WriteKeywordsText(physicalDirectory, updated);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not write the keywords into {directory}", physicalDirectory);
        }
        return Get(physicalDirectory).Keywords.Of(file).Count > 0;
    }
}
