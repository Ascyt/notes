using System.Buffers;
using Notes.Features.Markdown.References;

namespace Notes.Features.Keywords;

/// <summary>A keyword that files can use, with everything the directories above its entry say about it.</summary>
/// <param name="Name">All of it, with the prefixes.</param>
/// <param name="VirtualPath">The entry it is of ("" for the root).</param>
public sealed record EntryKeyword(string Name, string VirtualPath, KeywordStyle Style)
{
    public ReferenceType Type => Style.Type ?? ReferenceType.Default;

    /// <summary>What it is shown as, or null for what is written in the file.</summary>
    public string? Title => Style.Title?.Value;

    /// <summary>Its color in the rendered file, or null for that of what is around it.</summary>
    public KeywordColor? PreviewColor => Style.PreviewColor?.Value;

    /// <summary>The color of the text that is put in its place, or null for that of what is around it.</summary>
    public KeywordColor? InplaceColor => Style.InplaceColor?.Value;

    public bool IncludeWhitespace => Style.IncludeWhitespace ?? true;
    public bool RequireExplicitTag => Style.RequireExplicitTag ?? false;
}

/// <summary>What a text means as a keyword.</summary>
/// <param name="Part">What is after the keyword.</param>
/// <param name="Keywords">The entries that have it. Which of them count is for who reads the file.</param>
public readonly record struct KeywordMeaning(ReferencedPart Part, IReadOnlyList<EntryKeyword> Keywords);

/// <summary>The keywords that the files of a directory can use, of whoever may read them. Doesn't change.</summary>
public sealed class KeywordSet
{
    public static KeywordSet Empty { get; } = new([]);

    private static long _lastVersion;

    private readonly Dictionary<string, List<EntryKeyword>> _byName = new(StringComparer.Ordinal);
    private readonly SearchValues<string> _names;

    public KeywordSet(IEnumerable<EntryKeyword> keywords)
    {
        foreach (EntryKeyword keyword in keywords)
        {
            if (!_byName.TryGetValue(keyword.Name, out List<EntryKeyword>? same))
                _byName[keyword.Name] = same = [];
            same.Add(keyword);
        }
        _names = SearchValues.Create([.. _byName.Keys], StringComparison.Ordinal);
        FirstCharacters = [.. _byName.Keys.Select(name => name[0]).Distinct()];
    }

    /// <summary>Of its own for each set, so that what was found with one is told apart from what another finds.</summary>
    public long Version { get; } = Interlocked.Increment(ref _lastVersion);

    public bool IsEmpty => _byName.Count == 0;

    public IReadOnlyList<char> FirstCharacters { get; }

    /// <summary>All of them, those of the same name together.</summary>
    public IEnumerable<IReadOnlyList<EntryKeyword>> ByName => _byName.Values;

    /// <summary>Whether the text may mention one of them: false only if it doesn't. Quick, so that most texts needn't be parsed to find out.</summary>
    public bool MayBeIn(string text) => !IsEmpty && text.AsSpan().ContainsAny(_names);

    /// <summary>
    /// What the text (a keyword, maybe with a section or a variable after it) can mean, the longest name first: a <c>#</c> or <c>$</c> may be a
    /// part of the name (<c>C#</c>), so which it is may depend on the reader.
    /// </summary>
    /// <param name="isInBrackets">Whether it is written in angle brackets, which some keywords need.</param>
    public IEnumerable<KeywordMeaning> MeaningsOf(string text, bool isInBrackets)
    {
        List<(string Name, ReferencedPart Part)> readings = [(text, ReferencedPart.Whole)];
        if (ReferenceVariables.Split(text) is (var before, { } variable))
            readings.Add((before, new ReferencedPart("", variable)));
        for (int end = text.LastIndexOf('#'); end > 0; end = text.LastIndexOf('#', end - 1))
            readings.Add((text[..end], new ReferencedPart(text[end..])));

        foreach ((string name, ReferencedPart part) in readings)
            if (_byName.TryGetValue(name, out List<EntryKeyword>? all)
                && (isInBrackets ? all : [.. all.Where(keyword => !keyword.RequireExplicitTag)]) is { Count: > 0 } counting)
                yield return new KeywordMeaning(part, counting);
    }
}
