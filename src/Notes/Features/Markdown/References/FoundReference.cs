using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>
/// A path or a keyword as it is written in a file, and the directory of that file: a path leads from it, and it says which keywords count.
/// </summary>
/// <param name="IsInBrackets">Of a keyword (see <see cref="EntryReference"/>).</param>
public sealed record WrittenReference(string Directory, string Text, bool IsKeyword = false, bool IsInBrackets = false)
{
    /// <summary>
    /// The virtual path of the file, where that matters: its own keywords are ordinary text in it, and a part of the file itself is one of it.
    /// Null for a path, which leads to the same from every file of the directory.
    /// </summary>
    public string? File { get; init; }

    public bool IsOwnPart => IsKeyword && EntryReference.IsOwnPart(Text);
}

/// <summary>What a file has in it that it may mention itself (docs/usage/references.md, Of the file itself).</summary>
/// <param name="HasSection">Whether it has the section or field of the name.</param>
/// <param name="Text">Its text, or null if that isn't known: its title is the one it was saved with then.</param>
public sealed record FileParts(Func<string, bool> HasSection, IReadOnlyList<FieldValue> Fields, string? Text)
{
    public static FileParts Of(string text, ReferencesFound found) => new(found.Sections.ContainsKey, found.Fields, text);

    /// <summary>For a text that is only made of some of the fields of the file.</summary>
    public static FileParts OfFields(IReadOnlyList<FieldValue> fields)
        => new(section => fields.Any(field => field.Name.ToLowerInvariant() == section), fields, null);

    /// <summary>Whether the reference is to a section of its own file that isn't there, which is ordinary text.</summary>
    /// <param name="parts">What the files have in them, by their virtual paths.</param>
    public static bool AreMissing(WrittenReference written, IReadOnlyDictionary<string, FileParts> parts)
        => written.IsOwnPart && ReferencedPart.OfOwn(written.Text) is { Variable: null } part
            && (EntryReference.SectionOf(part.Fragment) is not { } section || written.File is null
                || !parts.TryGetValue(written.File, out FileParts? own) || !own.HasSection(section));
}

/// <summary>A reference that was found in a text.</summary>
/// <param name="TextPosition">Where its path or keyword is written in the text (elsewhere than the reference, for a link with a definition).</param>
/// <param name="Start">Where all of it starts in the text.</param>
/// <param name="End">The first character after it.</param>
/// <param name="SpaceBefore">How many spaces are directly before it, and <paramref name="SpaceAfter"/> after it.</param>
/// <param name="CanBeReplaced">Whether a file can be put in its place: not in the text of a link or the description of an image.</param>
/// <param name="Field">The field it is in, or null.</param>
public sealed record FoundReference(EntryReference Reference, int TextPosition, int Start, int End, int SpaceBefore, int SpaceAfter, bool CanBeReplaced,
    FieldAround? Field = null);

/// <summary>
/// A keyword that a backslash makes ordinary text, where Markdown itself wouldn't leave out the backslash. Whether the reader sees it depends on
/// whether the keyword counts for them, so it is looked up as a reference is.
/// </summary>
/// <param name="TextPosition">Where it is written in the text.</param>
public sealed record EscapedKeyword(EntryReference Reference, int TextPosition);

/// <summary>The field that a reference is in.</summary>
/// <param name="Value">What is in the field, or the start of it, which is enough to tell its type.</param>
/// <param name="IsWhole">Whether the reference is all of the value.</param>
public sealed record FieldAround(FieldValue Value, bool IsWhole);

/// <summary>What was found in a text: its references, in order, and its sections, by their names.</summary>
/// <param name="Sections">Where each is in the text: in several places if it is a field with several values.</param>
/// <param name="Took">How long looking for them took.</param>
/// <param name="TookTooLong">Whether it was given up.</param>
public sealed record ReferencesFound(IReadOnlyList<FoundReference> References, IReadOnlyDictionary<string, IReadOnlyList<SectionExtent>> Sections,
    TimeSpan Took, bool TookTooLong = false)
{
    /// <summary>The keywords in it that are ordinary text, but have to be looked up.</summary>
    public IReadOnlyList<EscapedKeyword> Escaped { get; init; } = [];

    /// <summary>The fields of the text, only looked for if it mentions a section of its own.</summary>
    public IReadOnlyList<FieldValue> Fields { get; init; } = [];

    public static ReferencesFound Nothing(TimeSpan took, bool tookTooLong = false)
        => new([], new Dictionary<string, IReadOnlyList<SectionExtent>>(), took, tookTooLong);
}
