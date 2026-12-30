using Notes.Features.Markdown.References;

namespace Notes.Features.Keywords;

// What the settings mean is specified in docs/administration/keywords.md. Keep the two in step.

/// <summary>A value that is written, and may be null: what isn't written at all is a null of this type.</summary>
public sealed record Written<T>(T Value);

/// <summary>A color as red, green and blue, a byte each (<c>0xRRGGBB</c>). Never kept as it was written.</summary>
public readonly record struct KeywordColor(int Rgb)
{
    /// <summary><c>#rrggbb</c>, for the configuration and for CSS.</summary>
    public override string ToString() => $"#{Rgb:x6}";
}

/// <summary>How a keyword is shown, as far as it is written (for one keyword, or by <see cref="KeywordDefault"/> for many): null is not written.</summary>
public sealed record KeywordStyle
{
    public ReferenceType? Type { get; init; }
    public Written<string?>? Title { get; init; }
    public bool? IncludeWhitespace { get; init; }
    public bool? RequireExplicitTag { get; init; }
    public KeywordColor? EditorColor { get; init; }
    public Written<KeywordColor?>? PreviewColor { get; init; }

    /// <summary>Of the text that is put in its place.</summary>
    public Written<KeywordColor?>? InplaceColor { get; init; }

    /// <summary>This style, with what it doesn't say taken from the other.</summary>
    public KeywordStyle Over(KeywordStyle other) => new()
    {
        Type = Type ?? other.Type,
        Title = Title ?? other.Title,
        IncludeWhitespace = IncludeWhitespace ?? other.IncludeWhitespace,
        RequireExplicitTag = RequireExplicitTag ?? other.RequireExplicitTag,
        EditorColor = EditorColor ?? other.EditorColor,
        PreviewColor = PreviewColor ?? other.PreviewColor,
        InplaceColor = InplaceColor ?? other.InplaceColor
    };
}

/// <summary>A keyword of an entry, as it is written.</summary>
/// <param name="Name">Without the prefix that directories above may put before it.</param>
/// <param name="Inherit">Whether the <see cref="KeywordDefault"/>s above count for it.</param>
public sealed record Keyword(string Name, bool Inherit, KeywordStyle Style);

/// <summary>What the keywords of the entries in a directory have in common.</summary>
/// <param name="Recursive">Whether it is for everything below, not only what is directly in the directory.</param>
public sealed record KeywordDefault(bool Recursive, string NamePrefix, KeywordStyle Style);

/// <summary>A directory whose keywords files can use.</summary>
/// <param name="Path">As it is written: from the root (<c>/people</c>), or from the directory it is set in (<c>.</c>, <c>../people</c>).</param>
/// <param name="Recursive">Whether the keywords of everything below it count too.</param>
public sealed record KeywordSource(string Path, bool Recursive);

/// <summary>What the <c>.keywords.json</c> of a directory says.</summary>
/// <param name="IncludeFrom">Where the keywords that the files in it and below can use are from; null is as the directory above.</param>
/// <param name="Default">What the keywords in it have in common, or null for nothing.</param>
/// <param name="Own">The keywords of the directory itself.</param>
/// <param name="OfFiles">Those of the files directly in it, by their names (in any case).</param>
public sealed record DirectoryKeywords(IReadOnlyList<KeywordSource>? IncludeFrom, KeywordDefault? Default, IReadOnlyList<Keyword> Own,
    IReadOnlyDictionary<string, IReadOnlyList<Keyword>> OfFiles)
{
    public static DirectoryKeywords None { get; } = new(null, null, [], new Dictionary<string, IReadOnlyList<Keyword>>());

    public bool SaySomething => IncludeFrom is not null || Default is not null || Own.Count > 0 || OfFiles.Values.Any(keywords => keywords.Count > 0);

    /// <summary>Whether anything is set that the dialog of the entry shows: of a file in the directory, or of the directory itself (null).</summary>
    public bool HasSome(string? file) => Of(file).Count > 0 || (file is null && (IncludeFrom is not null || Default is not null));

    /// <summary>Those of a file in the directory, or of the directory itself (null).</summary>
    public IReadOnlyList<Keyword> Of(string? file) => file is null ? Own : OfFiles.GetValueOrDefault(file) ?? [];
}
