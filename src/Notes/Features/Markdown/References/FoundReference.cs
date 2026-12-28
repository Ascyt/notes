using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>
/// A path or a keyword as it is written in a file, and the directory of that file: a path leads from it, and it says which keywords count.
/// </summary>
/// <param name="IsInBrackets">Of a keyword (see <see cref="EntryReference"/>).</param>
public sealed record WrittenReference(string Directory, string Text, bool IsKeyword = false, bool IsInBrackets = false);

/// <summary>A reference that was found in a text.</summary>
/// <param name="TextPosition">Where its path or keyword is written in the text (elsewhere than the reference, for a link with a definition).</param>
/// <param name="Start">Where all of it starts in the text.</param>
/// <param name="End">The first character after it.</param>
/// <param name="SpaceBefore">How many spaces are directly before it, and <paramref name="SpaceAfter"/> after it.</param>
/// <param name="CanBeReplaced">Whether a file can be put in its place: not in the text of a link or the description of an image.</param>
/// <param name="Field">The field it is in, or null.</param>
public sealed record FoundReference(EntryReference Reference, int TextPosition, int Start, int End, int SpaceBefore, int SpaceAfter, bool CanBeReplaced,
    FieldAround? Field = null);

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
    public static ReferencesFound Nothing(TimeSpan took, bool tookTooLong = false)
        => new([], new Dictionary<string, IReadOnlyList<SectionExtent>>(), took, tookTooLong);
}
