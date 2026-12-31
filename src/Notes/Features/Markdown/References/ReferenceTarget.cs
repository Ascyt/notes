using System.Text.Json.Serialization;
using Notes.Features.Keywords;

namespace Notes.Features.Markdown.References;

/// <summary>What the configuration says about how a keyword is shown.</summary>
/// <param name="Type">What it shows, or null where that isn't said.</param>
/// <param name="Title">What it is shown as, or null for what is written.</param>
/// <param name="IncludeWhitespace">Whether the spaces around it stay.</param>
public sealed record KeywordDisplay(ReferenceType? Type, string? Title, bool IncludeWhitespace)
{
    /// <summary>The color of its link or card, or null for the usual one.</summary>
    public KeywordColor? PreviewColor { get; init; }

    /// <summary>The color of the text that is put in its place, or null for that of the text around it.</summary>
    public KeywordColor? InplaceColor { get; init; }

    /// <summary>The color of what is written, in the editors, or null for the usual one.</summary>
    public KeywordColor? EditorColor { get; init; }
}

/// <summary>Where a reference leads, for who reads it.</summary>
/// <param name="Address">The address it is a link to.</param>
/// <param name="ShownFile">
/// The physical path of what can be shown in place, and mostly in a card (a markdown file, image, video or audio file the reader may open). Null
/// for anything else, which is only a link.
/// </param>
public sealed record ReferenceTarget(string Address, string? ShownFile = null)
{
    /// <summary>Whether there is something to see in a card.</summary>
    public bool HasCard => ShownFile is not null && Cards.ReferenceCardHandler.HasCard(ShownFile);

    /// <summary>For a reference by a keyword.</summary>
    public KeywordDisplay? Keyword { get; init; }

    /// <summary>The virtual path of the entry ("" for the root), or null for another site.</summary>
    public string? EntryPath { get; init; }

    /// <summary>Whether the reader may open the entry. (Otherwise a password locks it, and nothing is said of it.)</summary>
    public bool IsOpen { get; init; }

    /// <summary>What the listing shows the entry as. Only looked up for a field of a list, which shows its references by it.</summary>
    public string? EntryTitle { get; init; }

    /// <summary>The section it names, or null for none.</summary>
    public string? Section { get; init; }

    /// <summary>Whether it names a section that the file was found not to have (looked for only to put it in place).</summary>
    public bool LacksSection { get; init; }

    /// <summary>What it is to show about the entry (one of <see cref="ReferenceVariables"/>), or null.</summary>
    public string? Variable { get; init; }

    /// <summary>What that is, or the value of the field that <see cref="Section"/> names. Null for none, and where nothing is said of the entry.</summary>
    public string? Value { get; init; }

    /// <summary>What <see cref="Value"/> is made of, until the references in it are looked up (<see cref="MarkdownPreviews"/>); null then.</summary>
    [JsonIgnore]
    public WrittenValue? WrittenValue { get; init; }

    /// <summary>Whether there is nothing that could be put in place, though the reader may open the entry.</summary>
    public bool LacksWhatIsPutInPlace => LacksSection || (IsOpen && Variable is not null && Value is null);
}
