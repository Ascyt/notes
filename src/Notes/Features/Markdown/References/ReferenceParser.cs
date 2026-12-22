using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Notes.Features.Markdown.References;

/// <summary>
/// Finds the references in the text (docs/usage/references.md, How a reference is written). As a parser of Markdig it is never asked about
/// code, math or diagrams, nor about what a backslash made ordinary text.
/// </summary>
internal sealed class ReferenceParser : InlineParser
{
    public ReferenceParser() => OpeningCharacters = ['/', '.', '<'];

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        string text = slice.Text;
        bool isInBrackets = slice.CurrentChar == '<';
        int pathStart = slice.Start;
        if (isInBrackets)
            pathStart = SkipWhiteSpace(text, pathStart + 1, slice.End);
        else if (!StandsAtStart(processor, slice))
            return false;

        int pathEnd = pathStart; // (the first character after it)
        while (pathEnd <= slice.End && PathReference.MayContain(text[pathEnd]))
            pathEnd++;

        int end = pathEnd;
        if (isInBrackets)
        {
            end = SkipWhiteSpace(text, end, slice.End);
            if (end > slice.End || text[end] != '>')
                return false;
            end++;
        }
        else if (pathEnd <= slice.End && !char.IsWhiteSpace(text[pathEnd]))
            return false;
        else
            end = pathEnd = pathStart + PathReference.LengthWithoutPunctuation(text.AsSpan(pathStart, pathEnd - pathStart));

        string path = text[pathStart..pathEnd];
        if (PathReference.Parse(path) is not { } reference)
            return false;

        int sourceStart = processor.GetSourcePosition(slice.Start, out int line, out int column);
        ReferenceInline inline = new()
        {
            Reference = reference,
            Written = text[slice.Start..end],
            Span = new SourceSpan(sourceStart, sourceStart + end - slice.Start - 1),
            Line = line,
            Column = column,
            IsClosed = true
        };
        _ = inline.AppendChild(new LiteralInline(reference.Path));
        processor.Inline = inline;
        slice.Start = end;
        return true;
    }

    /// <summary>
    /// Whether only whitespace, or nothing, is before the path. A backslash there was escaped itself (the path would have been made ordinary
    /// text by it otherwise), so it is text that may be right before a reference.
    /// </summary>
    private static bool StandsAtStart(InlineProcessor processor, StringSlice slice)
    {
        // (The text may be a part of a longer one: what is before its start, such as the ">" of a quote, isn't before the path)
        if (processor.Root?.FirstChild is null)
            return true;
        int before = slice.Start - 1;
        while (before >= 0 && slice.Text[before] == '\\')
            before--;
        return before < 0 || char.IsWhiteSpace(slice.Text[before]);
    }

    private static int SkipWhiteSpace(string text, int from, int last)
    {
        while (from <= last && char.IsWhiteSpace(text[from]))
            from++;
        return from;
    }

    /// <summary>All references of the text, in order. The links to a path that have a type are made references here.</summary>
    public static List<ReferenceInline> ReferencesOf(MarkdownDocument document)
    {
        List<ReferenceInline> references = [];
        // (Listed first, as links are replaced)
        foreach (Inline inline in document.Descendants<Inline>().ToList())
        {
            if (inline is ReferenceInline reference)
                references.Add(reference);
            else if (inline is LinkInline { IsImage: false, Url: { } url } link && PathReference.Parse(url) is { Type: not null } written)
            {
                ReferenceInline replacement = new()
                {
                    Reference = written, Title = link.Title, Span = link.Span, Line = link.Line, Column = link.Column,
                    DefinedAt = link.Reference?.Span.Start
                };
                if (link.TryGetAttributes() is { } attributes)
                    replacement.SetAttributes(attributes);
                _ = link.ReplaceBy(replacement, copyChildren: true);
                replacement.IsClosed = true; // (only now: a closed one takes no text)
                references.Add(replacement);
            }
        }
        return references;
    }
}
