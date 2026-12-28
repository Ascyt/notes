using System.Text.Json.Serialization;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Listing;
using Notes.Features.Markdown.Titles;
using Notes.Features.Runner;

namespace Notes.Features.Markdown.References.InEditor;

[JsonConverter(typeof(JsonStringEnumConverter<SuggestionKind>))]
public enum SuggestionKind { Keyword, Directory, File, Section, Variable, Type }

/// <summary>A way in which a reference that is being typed can go on, for the script of the editor (reference-suggestions.ts).</summary>
/// <param name="Start">Where in what was sent the text goes, in place of all that is after it.</param>
/// <param name="Detail">What is shown next to it: a title or a value. Null for nothing.</param>
public sealed record ReferenceSuggestion(int Start, string Text, SuggestionKind Kind, string? Detail = null);

/// <param name="IsIncomplete">Whether there are more, so that it is to be asked again once more is typed.</param>
public sealed record SuggestedReferences(IReadOnlyList<ReferenceSuggestion> Suggestions, bool IsIncomplete = false);

/// <summary>
/// Finds how a reference that is being typed can go on (docs/usage/references.md, Suggestions). Only with what the user could find in the
/// listings (docs/development/security-specification.md, References).
/// </summary>
/// <remarks>Asked in the request of the user, as <see cref="ReferenceResolver"/> is.</remarks>
public sealed class ReferenceSuggestions(ReferenceResolver resolver, ReferenceValues values, KeywordIndex keywords, RunnerResolver runner,
    MarkdownPreviews previews, LiveDocuments documents, IPathService paths, EntryLocations locations, AccessTree tree, ListingArranger listing)
{
    public const int MostSuggestions = 1000;

    /// <summary>How many keywords are looked up to find those: more, as a user may not see most of them.</summary>
    private const int MostLookedUp = 5 * MostSuggestions;

    /// <summary>What is longer is no reference that anyone types.</summary>
    private const int MostCharacters = 1000;

    private const string LinkStart = "](";
    private static readonly SuggestedReferences None = new([]);

    /// <summary>What is written of a reference, and where.</summary>
    /// <param name="TextStart">Where it starts in what was sent: after the bracket it is in, if any.</param>
    private sealed record Typed(string Text, int TextStart, bool IsInBrackets, bool IsInLink, string Directory, MarkdownPage Page);

    /// <param name="written">What is before the cursor, from the last whitespace on, starting with the <c>&lt;</c> or <c>](</c> it is in, if any.</param>
    public async Task<SuggestedReferences> ForAsync(string written, MarkdownPage page)
    {
        if (written.Length > MostCharacters || written.Any(char.IsWhiteSpace))
            return None;
        bool isInBrackets = written.StartsWith('<'), isInLink = written.StartsWith(LinkStart, StringComparison.Ordinal);
        int start = isInBrackets ? 1 : isInLink ? LinkStart.Length : 0;
        Typed typed = new(written[start..], start, isInBrackets, isInLink, resolver.DirectoryOf(page.PhysicalPath), page);

        // From the end: the type, then what of the entry is meant, then which entry
        int nameStart = typed.Text.LastIndexOf('/') + 1;
        int colon = typed.Text.LastIndexOf(':'), dollar = typed.Text.LastIndexOf('$');
        int hash = typed.Text.LastIndexOf('#'); // (the name of a keyword may have one as well)
        if (colon > nameStart && TargetOf(typed, typed.Text[..colon]) is { } typedTarget)
            return new SuggestedReferences(TypesOf(typedTarget, start + colon));
        if (hash > 0 && TargetOf(typed, typed.Text[..hash]) is { } sectioned)
            return new SuggestedReferences(await SectionsOfAsync(typed, sectioned, start + hash));

        SuggestedReferences entries = IsPath(typed.Text) ? EntriesFor(typed, nameStart) : KeywordsFor(typed);
        return dollar > nameStart && TargetOf(typed, typed.Text[..dollar]) is { } described
            ? entries with { Suggestions = [.. VariablesOf(typed, described, start + dollar), .. entries.Suggestions] } : entries;
    }

    private static bool IsPath(string text)
        => text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)
            || (text.StartsWith('/') && !text.StartsWith("//", StringComparison.Ordinal));

    /// <summary>Where what is before a <c>:</c>, <c>#</c> or <c>$</c> leads, if the user may open it.</summary>
    private ReferenceTarget? TargetOf(Typed typed, string text)
    {
        bool isPath = IsPath(text);
        WrittenReference written = new(typed.Directory, text, IsKeyword: !isPath, IsInBrackets: !isPath && typed.IsInBrackets);
        return resolver.Resolve([written], typed.Page).GetValueOrDefault(written) is { IsOpen: true, EntryPath: not null } target ? target : null;
    }

    private static List<ReferenceSuggestion> TypesOf(ReferenceTarget target, int start)
        => [.. EntryReference.Types.Where(type => type.Value != ReferenceType.Inplace || target.ShownFile is not null || target.Value is not null)
            .Select(type => new ReferenceSuggestion(start, ":" + type.Key, SuggestionKind.Type))];

    private IEnumerable<ReferenceSuggestion> VariablesOf(Typed typed, ReferenceTarget target, int start)
        => paths.FindEntries([target.EntryPath!])[0] is not { } entry ? []
            : from variable in ReferenceVariables.All
              let value = values.ValueOf(typed.Page.Reader, entry, target.EntryPath!, new ReferencedPart("", variable))
              where value is not null
              select new ReferenceSuggestion(start, ReferenceVariables.Start + variable, SuggestionKind.Variable, value);

    private async Task<IReadOnlyList<ReferenceSuggestion>> SectionsOfAsync(Typed typed, ReferenceTarget target, int start)
    {
        if (paths.FindEntries([target.EntryPath!])[0] is not FileInfo file || !MarkdownTitles.IsMarkdown(file.Name)
            || await documents.CurrentTextOfAsync(file.FullName) is not { } text)
            return [];
        IEnumerable<string> names = (await previews.SectionsInAsync(text, resolver.DirectoryOf(file.FullName))).Where(CanBeWritten);
        // (The fields come first: they have a value to show)
        return [.. names.Select(name => new ReferenceSuggestion(start, "#" + name, SuggestionKind.Section,
            values.ValueOf(typed.Page.Reader, file, target.EntryPath!, new ReferencedPart("#" + name))))
            .OrderBy(section => section.Detail is null).Take(MostSuggestions)];
    }

    /// <summary>Whether the name of a section is one that a reference can have after its <c>#</c>.</summary>
    private static bool CanBeWritten(string section)
        => section.All(EntryReference.MayContain) && !section.Contains('%') && !section.Contains(':')
            && EntryReference.LengthWithoutPunctuation(section) == section.Length;

    /// <summary>What is in the directory that is written.</summary>
    private SuggestedReferences EntriesFor(Typed typed, int nameStart)
    {
        if (EntryReference.NamesOf(typed.Text[..nameStart], typed.Directory) is not { } names)
            return None;
        string name = typed.Text[nameStart..], decoded = Uri.UnescapeDataString(name);
        List<ReferenceSuggestion> found = [.. runner.OpenableIn(typed.Page.Reader, string.Join('/', names))
            .Where(entry => Has(entry.Name, decoded) || Has(entry.Title, decoded))
            .Select(entry => new ReferenceSuggestion(typed.TextStart + nameStart, EntryReference.WrittenNameOf(entry.Name) + (entry.IsDirectory ? "/" : ""),
                entry.IsDirectory ? SuggestionKind.Directory : SuggestionKind.File, entry.Title)).Take(MostSuggestions + 1)];
        return AtMost(found);
    }

    /// <summary>The keywords that count in the file and have what is typed in them, or in the title of their entry.</summary>
    private SuggestedReferences KeywordsFor(Typed typed)
    {
        List<ReferenceSuggestion> found = [];
        int lookedUp = 0;
        // (Those with it in their names first, so that they are found also where there are too many to look up all of them)
        IEnumerable<IReadOnlyList<EntryKeyword>> usable = keywords.UsableIn(typed.Directory).ByName
            .OrderBy(same => !Has(same[0].Name, typed.Text)).ThenBy(same => same[0].Name, StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyList<EntryKeyword>[] some in usable.Chunk(MostSuggestions))
        {
            // (All at once: each directory is read only once)
            IReadOnlyList<FileSystemInfo?> entries = paths.FindEntries([.. some.Select(same => same[0].VirtualPath)]);
            foreach ((IReadOnlyList<EntryKeyword> same, FileSystemInfo? entry) in some.Zip(entries))
                if (SuggestionOf(typed, same, entry) is { } suggestion)
                    found.Add(suggestion);
            lookedUp += some.Length;
            if (found.Count > MostSuggestions || lookedUp >= MostLookedUp)
                break;
        }
        return AtMost(found) with { IsIncomplete = found.Count > MostSuggestions || lookedUp >= MostLookedUp };
    }

    /// <param name="same">The keywords of the same name.</param>
    /// <param name="first">The entry of the first of them.</param>
    private ReferenceSuggestion? SuggestionOf(Typed typed, IReadOnlyList<EntryKeyword> same, FileSystemInfo? first)
    {
        bool needsBrackets = !typed.IsInBrackets && same.All(keyword => keyword.RequireExplicitTag);
        if (needsBrackets && typed.IsInLink)
            return null;

        FileSystemInfo? entry = first;
        if (same.Count > 1)
        {
            // (Which of them it means, if it is only one for the user)
            WrittenReference written = new(typed.Directory, same[0].Name, IsKeyword: true, IsInBrackets: typed.IsInBrackets || needsBrackets);
            entry = resolver.Resolve([written], typed.Page).GetValueOrDefault(written) is { IsOpen: true, EntryPath: { } path } ? paths.FindEntries([path])[0] : null;
        }
        if (entry is null || !tree.CanOpen(typed.Page.Reader, entry) || !tree.IsReachedFrom(typed.Page.Reader, entry.FullName, locations.Root.PhysicalPath))
            return null;

        string? title = listing.LookOf(typed.Page.Reader, entry.FullName, entry is DirectoryInfo, canRead: true).Title;
        return !Has(same[0].Name, typed.Text) && !Has(title, typed.Text) ? null
            : new ReferenceSuggestion(needsBrackets ? 0 : typed.TextStart, needsBrackets ? $"<{same[0].Name}>" : same[0].Name, SuggestionKind.Keyword,
                title ?? "/" + locations.ToVirtualPath(entry.FullName));
    }

    private static bool Has(string? text, string typed) => text?.Contains(typed, StringComparison.OrdinalIgnoreCase) == true;

    private static SuggestedReferences AtMost(List<ReferenceSuggestion> found)
        => new([.. found.Take(MostSuggestions)], found.Count > MostSuggestions);
}
