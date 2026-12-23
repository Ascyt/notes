using Markdig.Helpers;
using Markdig.Syntax.Inlines;

namespace Notes.Features.Markdown.References;

/// <summary>The spaces directly before and after a reference, on its line, which a keyword may leave out (<c>includeWhitespace</c>).</summary>
internal static class SurroundingWhitespace
{
    /// <summary>How many characters of it there are.</summary>
    public static (int Before, int After) LengthsOf(ReferenceInline reference)
        => (reference.PreviousSibling is LiteralInline before ? before.Content.Length - before.Content.AsSpan().TrimEnd().Length : 0,
            reference.NextSibling is LiteralInline after ? after.Content.Length - after.Content.AsSpan().TrimStart().Length : 0);

    public static void Remove(ReferenceInline reference)
    {
        (int beforeLength, int afterLength) = LengthsOf(reference);
        if (reference.PreviousSibling is LiteralInline before)
            before.Content = new StringSlice(before.Content.Text, before.Content.Start, before.Content.End - beforeLength);
        if (reference.NextSibling is LiteralInline after)
            after.Content = new StringSlice(after.Content.Text, after.Content.Start + afterLength, after.Content.End);
    }
}
