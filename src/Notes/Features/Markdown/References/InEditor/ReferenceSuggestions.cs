using System.Text.Json.Serialization;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Listing;
using Notes.Features.Markdown.Rendering;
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
public sealed class ReferenceSuggestions(ReferenceResolver resolver, ReferenceValues values, UsableKeywords keywords, RunnerResolver runner,
    MarkdownPreviews previews, LiveDocuments documents, IPathService paths, EntryLocations locations)
{
    public const int MostSuggestions = UsableKeywords.Most;

    /// <summary>What is longer is no reference that anyone types.</summary>
    private const int MostCharacters = 1000;

    private const string LinkStart = "](";
    private static readonly SuggestedReferences None = new([]);
    private static readonly IReadOnlyDictionary<string, FileParts> NoParts = new Dictionary<string, FileParts>();

    /// <summary>What is written of a reference, and where.</summary>
    /// <param name="TextStart">Where it starts in what was sent: after the bracket it is in, if any.</param>
    private sealed record Typed(string Text, int TextStart, bool IsInBrackets, bool IsInLink, SourceFile File, MarkdownPage Page);

    /// <param name="written">What is before the cursor, from the last whitespace on, starting with the <c>&lt;</c> or <c>](</c> it is in, if any.</param>
    public async Task<SuggestedReferences> ForAsync(string written, MarkdownPage page)
    {
        if (written.Length > MostCharacters || written.Any(char.IsWhiteSpace))
            return None;
        bool isInBrackets = written.StartsWith('<'), isInLink = written.StartsWith(LinkStart, StringComparison.Ordinal);
        int start = isInBrackets ? 1 : isInLink ? LinkStart.Length : 0;
        Typed typed = new(written[start..], start, isInBrackets, isInLink, resolver.PageFileOf(page.PhysicalPath), page);
        if (typed.Text is ['#' or ReferenceVariables.Start, ..])
            return new SuggestedReferences(await OwnPartsOfAsync(typed));

        // From the end: the type, then what of the entry is meant, then which entry
        int nameStart = typed.Text.LastIndexOf('/') + 1;
        int colon = typed.Text.LastIndexOf(':'), dollar = typed.Text.LastIndexOf('$');
        int hash = typed.Text.IndexOf('#');
        if (colon > nameStart && TargetOf(typed, typed.Text[..colon]) is { } typedTarget)
            return new SuggestedReferences(TypesOf(typedTarget, start + colon));
        if (hash > 0 && TargetOf(typed, typed.Text[..hash]) is { } sectioned)
            return new SuggestedReferences(await SectionsOfAsync(typed, sectioned, start + hash));

        SuggestedReferences entries = IsPath(typed.Text) ? await EntriesForAsync(typed, nameStart) : await KeywordsForAsync(typed);
        return dollar > nameStart && TargetOf(typed, typed.Text[..dollar]) is { } described
            ? entries with { Suggestions = [.. await VariablesOfAsync(typed, described, start + dollar), .. entries.Suggestions] } : entries;
    }

    /// <summary>What there is of the file itself, after nothing but a <c>#</c> or <c>$</c> and maybe more of it.</summary>
    private async Task<IReadOnlyList<ReferenceSuggestion>> OwnPartsOfAsync(Typed typed)
    {
        ReferenceTarget file = new("", typed.Page.PhysicalPath) { EntryPath = typed.File.Path, IsOpen = true };
        int colon = typed.Text.LastIndexOf(':');
        return colon > 0 ? EntryReference.IsOwnPart(typed.Text[..colon]) ? TypesOf(file, typed.TextStart + colon) : []
            : typed.Text[0] == '#' ? await SectionsOfAsync(typed, file, typed.TextStart)
            : typed.IsInLink ? [] : await VariablesOfAsync(typed, file, typed.TextStart);
    }

    private static bool IsPath(string text)
        => text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)
            || (text.StartsWith('/') && !text.StartsWith("//", StringComparison.Ordinal));

    /// <summary>Where what is before a <c>:</c>, <c>#</c> or <c>$</c> leads, if the user may open it.</summary>
    private ReferenceTarget? TargetOf(Typed typed, string text)
    {
        bool isPath = IsPath(text);
        WrittenReference written = new EntryReference(text, null, IsKeyword: !isPath, IsInBrackets: !isPath && typed.IsInBrackets).In(typed.File);
        return resolver.Resolve([written], typed.Page, NoParts).GetValueOrDefault(written) is { IsOpen: true, EntryPath: not null } target ? target : null;
    }

    private static List<ReferenceSuggestion> TypesOf(ReferenceTarget target, int start)
        => [.. EntryReference.Types.Where(type => type.Value != ReferenceType.Inplace || target.ShownFile is not null || target.Value is not null)
            .Select(type => new ReferenceSuggestion(start, ":" + type.Key, SuggestionKind.Type))];

    private async Task<IReadOnlyList<ReferenceSuggestion>> VariablesOfAsync(Typed typed, ReferenceTarget target, int start)
    {
        if (paths.FindEntries([target.EntryPath!])[0] is not { } entry)
            return [];
        List<ReferenceSuggestion> found = [];
        foreach (string variable in ReferenceVariables.All)
            if (await ShownAsync(typed, entry, target, new ReferencedPart("", variable)) is { } value)
                found.Add(new ReferenceSuggestion(start, ReferenceVariables.Start + variable, SuggestionKind.Variable, value));
        return found;
    }

    /// <summary>What a reference to the part of the entry would show.</summary>
    private Task<string?> ShownAsync(Typed typed, FileSystemInfo entry, ReferenceTarget target, ReferencedPart part)
        => previews.ShownAsync(values.ValueOf(typed.Page.Reader, entry, target.EntryPath!, part), typed.Page);

    private async Task<IReadOnlyList<ReferenceSuggestion>> SectionsOfAsync(Typed typed, ReferenceTarget target, int start)
    {
        if (paths.FindEntries([target.EntryPath!])[0] is not FileInfo file || !MarkdownTitles.IsMarkdown(file.Name)
            || await documents.CurrentTextOfAsync(file.FullName) is not { } text)
            return [];
        IEnumerable<string> names = (await previews.SectionsInAsync(text, resolver.PageFileOf(file.FullName))).Where(CanBeWritten);
        // (The fields come first: they have a value to show)
        List<ReferenceSuggestion> sections = [];
        foreach (string name in names)
            sections.Add(new ReferenceSuggestion(start, "#" + name, SuggestionKind.Section, await ShownAsync(typed, file, target, new ReferencedPart("#" + name))));
        return [.. sections.OrderBy(section => section.Detail is null).Take(MostSuggestions)];
    }

    /// <summary>Whether the name of a section is one that a reference can have after its <c>#</c>.</summary>
    private static bool CanBeWritten(string section)
        => section.All(EntryReference.MayContain) && !section.Contains('%') && !section.Contains(':')
            && EntryReference.LengthWithoutPunctuation(section) == section.Length;

    /// <summary>What is in the directory that is written.</summary>
    private async Task<SuggestedReferences> EntriesForAsync(Typed typed, int nameStart)
    {
        if (EntryReference.NamesOf(typed.Text[..nameStart], typed.File.Directory) is not { } names)
            return None;
        string name = typed.Text[nameStart..], decoded = Uri.UnescapeDataString(name);
        List<ReferenceSuggestion> found = [.. (await runner.OpenableInAsync(typed.Page.Reader, string.Join('/', names)))
            .Where(entry => Has(entry.Name, decoded) || Has(entry.Title, decoded))
            .Select(entry => new ReferenceSuggestion(typed.TextStart + nameStart, EntryReference.WrittenNameOf(entry.Name) + (entry.IsDirectory ? "/" : ""),
                entry.IsDirectory ? SuggestionKind.Directory : SuggestionKind.File, entry.Title)).Take(MostSuggestions + 1)];
        return AtMost(found);
    }

    /// <summary>The keywords that count in the file and have what is typed in them, or in the title of their entry.</summary>
    private async Task<SuggestedReferences> KeywordsForAsync(Typed typed)
    {
        (IReadOnlyList<UsableKeyword> found, bool isIncomplete) = await keywords.FindAsync(typed.File, typed.Page, typed.Text, typed.IsInBrackets);
        // (The target of a link ends where its parenthesis does, so punctuation at the end needs no brackets there)
        return AtMost([.. found.Where(keyword => !typed.IsInLink || !keyword.RequiresTag)
            .Select(keyword => (Keyword: keyword, NeedsBrackets: !typed.IsInBrackets && !typed.IsInLink && keyword.OnlyCountsInBrackets))
            .Select(usable => new ReferenceSuggestion(usable.NeedsBrackets ? 0 : typed.TextStart,
                usable.NeedsBrackets ? $"<{usable.Keyword.Name}>" : usable.Keyword.Name, SuggestionKind.Keyword,
                usable.Keyword.Title ?? "/" + locations.ToVirtualPath(usable.Keyword.Entry.FullName)))]) with { IsIncomplete = isIncomplete };
    }

    private static bool Has(string? text, string typed) => text?.Contains(typed, StringComparison.OrdinalIgnoreCase) == true;

    private static SuggestedReferences AtMost(List<ReferenceSuggestion> found)
        => new([.. found.Take(MostSuggestions)], found.Count > MostSuggestions);
}
