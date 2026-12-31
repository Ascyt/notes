namespace Notes.Features.Keywords.Editing;

/// <summary>A fold in the list of usable keywords: those of the entries in a directory, and the directories in it that have some further down.</summary>
/// <param name="Name">Its name, or the path from the fold it is in where there is nothing else on the way ("" for the root).</param>
/// <param name="Keywords">Those of the entries directly in it.</param>
public sealed record KeywordDirectory(string Name, IReadOnlyList<KeywordDirectory> Directories, IReadOnlyList<ListedKeyword> Keywords)
{
    /// <summary>How many there are in it, also further down.</summary>
    public int Count { get; } = Keywords.Count + Directories.Sum(directory => directory.Count);

    /// <summary>The root with all of them, each where its entry is. They keep their order.</summary>
    public static KeywordDirectory TreeOf(IEnumerable<ListedKeyword> keywords)
        => Of("", [.. keywords.Select(keyword => (keyword.EntryPath.Split('/', StringSplitOptions.RemoveEmptyEntries), keyword))], depth: 0);

    /// <param name="keywords">What is in it, with the names on the way from the root to each entry.</param>
    /// <param name="depth">How many of those names lead to the directory.</param>
    private static KeywordDirectory Of(string name, List<(string[] Names, ListedKeyword Keyword)> keywords, int depth)
    {
        // (The root itself has no name at all, and is listed in itself)
        KeywordDirectory directory = new(name,
            [.. keywords.Where(keyword => keyword.Names.Length > depth + 1).GroupBy(keyword => keyword.Names[depth], StringComparer.OrdinalIgnoreCase)
                .OrderBy(below => below.Key, StringComparer.OrdinalIgnoreCase).Select(below => Of(below.Key, [.. below], depth + 1))],
            [.. keywords.Where(keyword => keyword.Names.Length <= depth + 1).Select(keyword => keyword.Keyword)]);
        // One with nothing but another directory in it would only be one more fold to open
        return name != "" && directory is { Keywords: [], Directories: [var only] } ? only with { Name = name + "/" + only.Name } : directory;
    }
}
