using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>Which keywords (and parts of the file itself) count in a text: anything else is ordinary text, as it would be if there were no keywords.</summary>
/// <param name="FirstCharacters">What they start with, so that a text is only looked at closely where one may be.</param>
/// <param name="Counts">
/// Whether a text (a keyword, maybe with a section after it) is one, at a position of the whole text, and in angle brackets or not.
/// </param>
public sealed record KeywordsInText(IReadOnlyCollection<char> FirstCharacters, Func<int, string, bool, bool> Counts)
{
    /// <summary>Those of the references that are known: what isn't among them is ordinary text.</summary>
    public static KeywordsInText? Among(IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references, MarkdownSource source)
    {
        HashSet<char> firstCharacters = [.. (references?.Keys ?? []).Where(written => written.IsKeyword).Select(written => written.Text[0])];
        return firstCharacters.Count == 0 ? null : new KeywordsInText(firstCharacters, (position, text, isInBrackets)
            => references!.ContainsKey(new EntryReference(text, null, IsKeyword: true, isInBrackets).In(source.PartAt(position).File)));
    }
}
