using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Listing;
using Notes.Features.Markdown.Cards;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Markdown.References;

/// <summary>A keyword that means one entry to who asks.</summary>
/// <param name="RequiresTag">Whether it only counts in angle brackets, as its settings say.</param>
/// <param name="HasCard">Whether its entry has a card.</param>
/// <param name="Title">What the listing shows its entry as, or null for its name.</param>
public sealed record UsableKeyword(EntryKeyword Keyword, bool RequiresTag, FileSystemInfo Entry, bool HasCard, string? Title)
{
    public string Name => Keyword.Name;

    /// <summary>Also where it ends with what would be the punctuation of the sentence.</summary>
    public bool OnlyCountsInBrackets => RequiresTag || EntryReference.LengthWithoutPunctuation(Name) != Name.Length;

    /// <summary>What it is shown as where the file doesn't say: what can't be shown as its type says is a link.</summary>
    public ReferenceType ShownAs
        => Keyword.Type switch
        {
            ReferenceType.Default when !HasCard => ReferenceType.Link,
            ReferenceType.Inplace when !ReferenceResolver.CanBeShown(Entry) => ReferenceType.Link,
            _ => Keyword.Type
        };
}

/// <summary>
/// The keywords that files can use, as a list for someone: only of entries they could find in the listings
/// (docs/development/security-specification.md, References), and none that several entries have.
/// </summary>
/// <remarks>Asked in the request of the user, as <see cref="ReferenceResolver"/> is.</remarks>
public sealed class UsableKeywords(ReferenceResolver resolver, KeywordIndex keywords, IPathService paths, EntryLocations locations, AccessTree tree,
    ListingArranger listing, ShownTitles titles, EntryCards cards)
{
    public const int Most = 1000;

    /// <summary>How many keywords are looked up to find those: more, as a user may not see most of them.</summary>
    private const int MostLookedUp = 5 * Most;

    private static readonly IReadOnlyDictionary<string, FileParts> NoParts = new Dictionary<string, FileParts>();

    /// <summary>
    /// Those with the text in them, or in the title of their entry. Maybe a few more than <see cref="Most"/>; incomplete where there may be others.
    /// </summary>
    /// <param name="file">The file that uses them, whose own ones are left out. One without a path is any file of the directory.</param>
    /// <param name="isInBrackets">Whether it is for a place in angle brackets.</param>
    public async Task<(IReadOnlyList<UsableKeyword> Found, bool IsIncomplete)> FindAsync(SourceFile file, MarkdownPage page, string text = "",
        bool isInBrackets = false)
    {
        List<UsableKeyword> found = [];
        int lookedUp = 0;
        // (Those with it in their names first, so that they are found also where there are too many to look up all of them)
        IEnumerable<IReadOnlyList<EntryKeyword>> usable = keywords.UsableIn(file.Directory).ByName
            .Where(same => same.Any(keyword => !string.Equals(keyword.VirtualPath, file.Path, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(same => !Has(same[0].Name, text)).ThenBy(same => same[0].Name, StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyList<EntryKeyword>[] some in usable.Chunk(Most))
        {
            // (All at once: each directory is read only once)
            IReadOnlyList<FileSystemInfo?> entries = paths.FindEntries([.. some.Select(same => same[0].VirtualPath)]);
            List<UsableKeyword> openable = [.. some.Zip(entries).Select(pair => IfUsable(file, page, isInBrackets, pair.First, pair.Second)).OfType<UsableKeyword>()];
            found.AddRange((await titles.InAsync(openable, page.Reader, keyword => keyword.Entry.FullName, keyword => keyword.Title,
                    (keyword, title) => keyword with { Title = title }))
                .Where(keyword => Has(keyword.Name, text) || Has(keyword.Title, text)));
            lookedUp += some.Length;
            if (found.Count > Most || lookedUp >= MostLookedUp)
                break;
        }
        return (found, found.Count > Most || lookedUp >= MostLookedUp);
    }

    /// <param name="same">The keywords of the same name.</param>
    /// <param name="first">The entry of the first of them.</param>
    private UsableKeyword? IfUsable(SourceFile file, MarkdownPage page, bool isInBrackets, IReadOnlyList<EntryKeyword> same, FileSystemInfo? first)
    {
        bool requiresTag = same.All(keyword => keyword.RequireExplicitTag);
        EntryKeyword? meant = same[0];
        FileSystemInfo? entry = first;
        if (same.Count > 1)
        {
            // (Which of them it means, if it is only one for the user)
            WrittenReference written = new EntryReference(meant.Name, null, IsKeyword: true, IsInBrackets: isInBrackets || requiresTag).In(file);
            string? path = resolver.Resolve([written], page, NoParts).GetValueOrDefault(written) is { IsOpen: true } target ? target.EntryPath : null;
            meant = path is null ? null : same.FirstOrDefault(keyword => string.Equals(keyword.VirtualPath, path, StringComparison.OrdinalIgnoreCase));
            entry = meant is null ? null : paths.FindEntries([meant.VirtualPath])[0];
        }
        return meant is null || entry is null || !tree.CanOpen(page.Reader, entry) || !tree.IsReachedFrom(page.Reader, entry.FullName, locations.Root.PhysicalPath)
            ? null
            : new UsableKeyword(meant, requiresTag, entry, cards.HasCard(page.Reader, entry.FullName, entry is DirectoryInfo),
                listing.LookOf(page.Reader, entry.FullName, entry is DirectoryInfo, canRead: true).Title);
    }

    private static bool Has(string? text, string part) => text?.Contains(part, StringComparison.OrdinalIgnoreCase) == true;
}
