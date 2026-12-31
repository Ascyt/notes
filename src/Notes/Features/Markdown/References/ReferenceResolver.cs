using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Listing;
using Notes.Features.Markdown.Cards;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.Passwords;
using Notes.Features.Redirects;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Markdown.References;

/// <summary>
/// Finds where the references in a markdown file lead, for who reads it (docs/development/security-specification.md, References): a path that
/// leads nowhere and one to an entry the reader may not open are the same here, and so are a keyword of such an entry and any other word.
/// </summary>
/// <remarks>Asks for the permissions of the reader and the passwords their browser has unlocked, so it is to be asked in their request.</remarks>
public sealed class ReferenceResolver(IPathService paths, EntryLocations locations, AccessTree tree, PasswordLocks locks, ArchivedFolders archives,
    RedirectFollower redirects, KeywordIndex keywords, ListingArranger listing, ReferenceValues values, EntryCards cards)
{
    /// <summary>
    /// The keywords and parts of the file itself that may be meant in the text, whoever reads it, and what tells them apart from others (for a
    /// cache); null if there are none.
    /// </summary>
    public (KeywordsInText Keywords, string Version)? KeywordsIn(MarkdownSource source)
    {
        Dictionary<string, KeywordSet> sets = new(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in source.Parts.Select(part => part.File.Directory).Distinct(StringComparer.OrdinalIgnoreCase))
            if (keywords.UsableIn(directory) is var usable && usable.MayBeIn(source.Text))
                sets[directory] = usable;
        bool mayHaveOwnParts = EntryReference.MayOwnPartsBeIn(source.Text);
        if (sets.Count == 0 && !mayHaveOwnParts)
            return null;
        IEnumerable<char> firstCharacters = sets.Values.SelectMany(set => set.FirstCharacters).Concat(mayHaveOwnParts ? EntryReference.OwnPartStarts : []);
        return (new KeywordsInText([.. firstCharacters.Distinct()], (position, text, isInBrackets) => EntryReference.IsOwnPart(text)
                || (sets.TryGetValue(source.PartAt(position).File.Directory, out KeywordSet? set) && set.MeaningOf(text, isInBrackets) is not null)),
            string.Join(',', sets.Select(set => $"{set.Key}:{set.Value.Version}")));
    }

    /// <summary>Whether the reference may be one that a file is put in the place of, as far as can be told without knowing who reads it.</summary>
    public bool MayBeInplace(string directory, EntryReference reference)
        => reference.Type is { } type ? type == ReferenceType.Inplace
            : reference.IsKeyword && keywords.UsableIn(directory).MeaningOf(reference.Text, reference.IsInBrackets)
                ?.Keywords.Any(keyword => keyword.Type == ReferenceType.Inplace) == true;

    /// <summary>
    /// Where each of the references leads, null for nowhere (or for a keyword that several entries have). A keyword that isn't one for the reader
    /// is left out: it is ordinary text. So are one of the file it is written in, and a part of that file that it doesn't have.
    /// </summary>
    /// <param name="parts">What the files have in them that the references are written in, by their virtual paths.</param>
    public IReadOnlyDictionary<WrittenReference, ReferenceTarget?> Resolve(IReadOnlyList<WrittenReference> references, MarkdownPage page,
        IReadOnlyDictionary<string, FileParts> parts)
    {
        Dictionary<WrittenReference, ReferenceTarget?> targets = ResolvePaths([.. references.Where(written => !written.IsKeyword)], page);
        foreach (WrittenReference written in references.Where(written => written is { IsKeyword: true, IsOwnPart: false }))
            if (keywords.UsableIn(written.Directory).MeaningOf(written.Text, written.IsInBrackets) is { } meaning
                && TargetsOf(meaning, written.File, page).Take(2).ToList() is { Count: > 0 } readable)
                targets[written] = readable.Count == 1 ? readable[0] : null;
        AddOwnParts([.. references.Where(written => written.IsOwnPart && !FileParts.AreMissing(written, parts))], page, parts, targets);
        return targets;
    }

    /// <summary>What <c>$title</c> and the like are: only text, as they would lead to the page they are on.</summary>
    private static readonly KeywordDisplay OwnVariable = new(ReferenceType.Inplace, Title: null, IncludeWhitespace: true);

    /// <summary>Adds where the references to parts of their own files lead. What isn't known of a file is left out.</summary>
    private void AddOwnParts(IReadOnlyList<WrittenReference> own, MarkdownPage page, IReadOnlyDictionary<string, FileParts> parts,
        Dictionary<WrittenReference, ReferenceTarget?> targets)
    {
        string[] files = [.. own.Select(written => written.File).OfType<string>().Distinct()];
        Dictionary<string, FileSystemInfo?> entries = page.IsEarlierState ? [] : files.Zip(paths.FindEntries(files)).ToDictionary(file => file.First, file => file.Second);
        foreach (WrittenReference written in own)
        {
            ReferencedPart part = ReferencedPart.OfOwn(written.Text);
            if (page.IsEarlierState)
            {
                if (part.Variable is null)
                    targets[written] = LinkTo(written.File!, part);
            }
            else if (written.File is { } file && entries[file] is { } entry && tree.CanOpen(page.Reader, entry)
                && TargetOf(page.Reader, entry, file, part, parts.GetValueOrDefault(file)) is { } target && (part.Variable is null || target.Value is not null))
                targets[written] = part.Variable is null ? target : target with { Keyword = OwnVariable };
        }
    }

    /// <summary>
    /// What the keyword leads to, of the entries with it that the reader may open. One that only a password locks is a link that says nothing
    /// else of it.
    /// </summary>
    /// <param name="writtenIn">The virtual path of the file it is written in, which it never leads to.</param>
    private IEnumerable<ReferenceTarget> TargetsOf(KeywordMeaning meaning, string? writtenIn, MarkdownPage page)
    {
        EntryKeyword[] others = [.. meaning.Keywords.Where(keyword => !string.Equals(keyword.VirtualPath, writtenIn, StringComparison.OrdinalIgnoreCase))];
        IReadOnlyList<FileSystemInfo?> found = paths.FindEntries([.. others.Select(keyword => keyword.VirtualPath)]);
        foreach ((EntryKeyword keyword, FileSystemInfo? entry) in others.Zip(found))
        {
            KeywordDisplay display = new(keyword.Style.Type, keyword.Title, keyword.IncludeWhitespace)
            {
                PreviewColor = keyword.PreviewColor, InplaceColor = keyword.InplaceColor, EditorColor = keyword.Style.EditorColor
            };
            if (entry is not null && tree.CanOpen(page.Reader, entry))
                yield return (page.IsEarlierState ? LinkTo(keyword.VirtualPath, meaning.Part)
                    : TargetOf(page.Reader, entry, keyword.VirtualPath, meaning.Part)!) with { Keyword = display };
            else if (entry is not null ? IsOnlyLocked(page.Reader, entry) : IsInZipped(page.Reader, keyword.VirtualPath))
                yield return LinkTo(keyword.VirtualPath, meaning.Part) with
                {
                    Keyword = display with { Title = null, PreviewColor = null, InplaceColor = null, EditorColor = null }
                };
        }
    }

    /// <summary>Whether the reader may open the entry itself, once they have unlocked what a password locks.</summary>
    private bool IsOnlyLocked(ClaimsPrincipal reader, FileSystemInfo entry)
    {
        using (locks.IgnoringLocks())
            return tree.CanOpen(reader, entry);
    }

    /// <summary>
    /// Whether the entry is a file directly in a zipped directory, whose configuration (which is next to the archive) says that the reader may
    /// open it. Whether it really is in there isn't looked up.
    /// </summary>
    private bool IsInZipped(ClaimsPrincipal reader, string virtualPath)
    {
        int end = virtualPath.LastIndexOf('/');
        if (end < 0 || paths.ToPhysicalPath(virtualPath[..end]) is not { } directory || !archives.IsZipped(directory))
            return false;
        using (locks.IgnoringLocks())
            return tree.CanOpen(reader, directory)
                && tree.GetAccess(reader, Path.Combine(directory, virtualPath[(end + 1)..]), isDirectory: false).CanRead;
    }

    private Dictionary<WrittenReference, ReferenceTarget?> ResolvePaths(IReadOnlyList<WrittenReference> writtenPaths, MarkdownPage page)
    {
        List<(WrittenReference Written, string? VirtualPath, ReferencedPart Part)> wanted = [.. writtenPaths.Select(written =>
        {
            (string path, ReferencedPart part) = ReferencedPart.Split(written.Text);
            return (written, EntryReference.NamesOf(path, written.Directory) is { } names ? string.Join('/', names) : null, part);
        })];

        Dictionary<WrittenReference, ReferenceTarget?> targets = [];
        if (page.IsEarlierState)
        {
            // What was there then is found out by opening it
            foreach ((WrittenReference written, string? virtualPath, ReferencedPart part) in wanted)
                targets[written] = virtualPath is null ? null : LinkTo(virtualPath, part);
            return targets;
        }

        // (All at once: each directory is read only once, however many of the paths are in it)
        IReadOnlyList<FileSystemInfo?> found = paths.FindEntries([.. wanted.Select(path => path.VirtualPath ?? "")]);
        for (int i = 0; i < wanted.Count; i++)
        {
            (WrittenReference written, string? virtualPath, ReferencedPart part) = wanted[i];
            targets[written] = virtualPath is null ? null
                : found[i] is { } entry ? TargetOf(page.Reader, entry, virtualPath, part)
                : TargetOfMissing(page.Reader, virtualPath, part) ?? TargetOfRedirect(page.Reader, virtualPath, part);
        }
        return targets;
    }

    /// <summary>Those of the entries (virtual paths) that the reader may open, and that have a card for them.</summary>
    public IReadOnlySet<string> WithCard(IReadOnlyList<string> virtualPaths, ClaimsPrincipal reader)
        => virtualPaths.Zip(paths.FindEntries(virtualPaths))
            .Where(linked => linked.Second is { } entry && tree.CanOpen(reader, entry) && cards.HasCard(reader, entry.FullName, entry is DirectoryInfo))
            .Select(linked => linked.First).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The virtual path of the directory the file is in ("" for the root), which the paths in it lead from.</summary>
    public string DirectoryOf(string physicalPath)
    {
        string virtualPath = locations.ToVirtualPath(physicalPath);
        int end = virtualPath.LastIndexOf('/');
        return end < 0 ? "" : virtualPath[..end];
    }

    /// <summary>What a part of a text says of the file it is from, when that isn't the page's own.</summary>
    public SourceFile SourceFileOf(string physicalPath)
        => new(DirectoryOf(physicalPath), VirtualPaths.ToAddress(locations.ToVirtualPath(physicalPath)), locations.ToVirtualPath(physicalPath));

    /// <summary>The same for the page's own.</summary>
    public SourceFile PageFileOf(string physicalPath) => SourceFileOf(physicalPath) with { Address = null };

    /// <summary>A link that says nothing of what is there: its address is the path as it is written.</summary>
    private static ReferenceTarget LinkTo(string virtualPath, ReferencedPart part)
        => new(VirtualPaths.ToAddress(virtualPath) + part.Fragment)
        {
            EntryPath = virtualPath, Section = EntryReference.SectionOf(part.Fragment), Variable = part.Variable
        };

    /// <summary>The target with what the listing shows its entry as, for who reads it.</summary>
    /// <param name="written">How that is written in the file, or null if it isn't from there.</param>
    public ReferenceTarget WithTitle(ReferenceTarget target, ClaimsPrincipal reader, out WrittenValue? written)
    {
        written = null;
        if (target is not { IsOpen: true, EntryPath: { } virtualPath } || paths.ToPhysicalPath(virtualPath) is not { } physicalPath)
            return target;
        bool isDirectory = Directory.Exists(physicalPath);
        string? title = listing.LookOf(reader, physicalPath, isDirectory, canRead: true).Title;
        written = isDirectory ? null : values.WrittenTitleOf(new FileInfo(physicalPath), title);
        return target with { EntryTitle = title ?? (virtualPath == "" ? null : Path.GetFileName(virtualPath)) };
    }

    /// <summary>Whether what is in the entry can be shown in place of a reference to it; to anything else it is a link.</summary>
    public static bool CanBeShown(FileSystemInfo entry)
        => entry is FileInfo && (MarkdownTitles.IsMarkdown(entry.Name) || MediaTypes.KindOf(entry.Name) is not (MediaKind.None or MediaKind.Pdf));

    /// <param name="own">What the file has in it, for a reference to itself.</param>
    private ReferenceTarget? TargetOf(ClaimsPrincipal reader, FileSystemInfo entry, string virtualPath, ReferencedPart part, FileParts? own = null)
    {
        if (!tree.CanOpen(reader, entry))
            return OnlyPasswordLocks(reader, entry.FullName) ? LinkTo(virtualPath, part) : null;
        string entryPath = paths.ToVirtualPath(entry.FullName);
        ReferenceValue value = values.ValueOf(reader, entry, entryPath, part, own);
        return new ReferenceTarget(VirtualPaths.ToAddress(entryPath) + part.Fragment, CanBeShown(entry) ? entry.FullName : null)
        {
            EntryPath = entryPath, IsOpen = true, HasCard = cards.HasCard(reader, entry.FullName, entry is DirectoryInfo), Section = EntryReference.SectionOf(part.Fragment), Variable = part.Variable,
            Value = value.Text, WrittenValue = value.Written
        };
    }

    /// <summary>
    /// A path where nothing is, inside a directory that a password locks or that is zipped: what is in there isn't told, or not known, so it is
    /// a link in any case.
    /// </summary>
    private ReferenceTarget? TargetOfMissing(ClaimsPrincipal reader, string virtualPath, ReferencedPart part)
    {
        for (int end = virtualPath.LastIndexOf('/'); end > 0; end = virtualPath.LastIndexOf('/', end - 1))
        {
            if (paths.ToPhysicalPath(virtualPath[..end]) is not { } above)
                continue;
            bool isClosed = OnlyPasswordLocks(reader, above) || (archives.IsZipped(above) && tree.CanOpen(reader, above));
            return isClosed ? LinkTo(virtualPath, part) : null;
        }
        // (Nothing above it is there but the root, which a password may lock as well)
        return OnlyPasswordLocks(reader, locations.Root.PhysicalPath) ? LinkTo(virtualPath, part) : null;
    }

    /// <summary>What the target of the redirect on the path is, if there is one: a reference may be written with a short name, as an address may.</summary>
    private ReferenceTarget? TargetOfRedirect(ClaimsPrincipal reader, string virtualPath, ReferencedPart part)
    {
        FollowedAddress followed = redirects.Follow(reader, virtualPath);
        if (followed.OtherSite is not null)
            return LinkTo(virtualPath, part) with { EntryPath = null }; // (the app sends the browser there)
        if (followed.LeadsNowhere || (followed.VirtualPath == virtualPath && followed.Query == ""))
            return null;

        ReferenceTarget? target = paths.FindEntries([followed.VirtualPath])[0] is { } entry
            ? TargetOf(reader, entry, followed.VirtualPath, part)
            : TargetOfMissing(reader, followed.VirtualPath, part);
        return target is null ? null : target with
        {
            Address = target.Address[..(target.Address.Length - part.Fragment.Length)] + followed.Query + part.Fragment,
            ShownFile = followed.Query == "" ? target.ShownFile : null, HasCard = followed.Query == "" && target.HasCard
        };
    }

    /// <summary>
    /// Whether a password locks the entry or a directory above it, and the reader could open what it locks otherwise (the outermost one, which
    /// is what following the link asks the password of). Nothing is said of what is inside of that.
    /// </summary>
    private bool OnlyPasswordLocks(ClaimsPrincipal reader, string physicalPath)
    {
        if (locks.FirstLocked(physicalPath) is null)
            return false;
        string outermost = physicalPath;
        for (string? above = physicalPath; above is not null; above = locations.ParentOf(above))
            if (locks.FirstLocked(above) is not null)
                outermost = above;
        using (locks.IgnoringLocks())
            return tree.CanOpen(reader, outermost);
    }
}
