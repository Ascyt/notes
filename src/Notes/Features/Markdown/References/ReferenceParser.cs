using Markdig;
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
    /// <summary>What is longer (up to the next whitespace) isn't looked at for a keyword, so that no text can make that slow.</summary>
    private const int MostKeywordCharacters = 1000;

    /// <param name="firstCharacters">What the keywords start with that may be in the text.</param>
    public ReferenceParser(IEnumerable<char> firstCharacters) => OpeningCharacters = [.. firstCharacters.Union(['/', '.', '<', '\\'])];

    /// <summary>What the parser of a text is given, so that the keywords that count in it are found.</summary>
    public static void SetKeywords(MarkdownParserContext context, KeywordsInText? keywords)
    {
        if (keywords is not null)
            context.Properties[typeof(KeywordsInText)] = keywords;
    }

    private static KeywordsInText? KeywordsOf(MarkdownParserContext? context)
        => context?.Properties.GetValueOrDefault(typeof(KeywordsInText)) as KeywordsInText;

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        if (slice.CurrentChar == '\\')
            return MatchEscaped(processor, ref slice);

        string text = slice.Text;
        bool isInBrackets = slice.CurrentChar == '<';
        int start = slice.Start;
        if (isInBrackets)
            start = SkipWhiteSpace(text, start + 1, slice.End);
        else if (!StandsAtStart(processor, slice))
            return false;

        if ((FindPath(text, start, slice.End, isInBrackets) ?? FindKeyword(processor, text, slice, start, isInBrackets)) is not var (reference, end))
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
        _ = inline.AppendChild(new LiteralInline(reference.Text));
        processor.Inline = inline;
        slice.Start = end;
        return true;
    }

    /// <summary>
    /// Leaves out a backslash that makes a keyword ordinary text. Markdown itself does so before punctuation, but keeps it before anything else
    /// that a keyword may start with.
    /// </summary>
    private static bool MatchEscaped(InlineProcessor processor, ref StringSlice slice)
    {
        string text = slice.Text;
        int start = slice.Start + 1;
        if (start > slice.End || text[start].IsAsciiPunctuation())
            return false;
        bool isInBrackets = IsAfterBracket(text, slice.Start);
        if ((!isInBrackets && !StandsAtStart(processor, slice)) || FindKeyword(processor, text, slice, start, isInBrackets) is not var (reference, _))
            return false;

        int position = processor.GetSourcePosition(slice.Start, out int line, out int column);
        // (Only its first character: what is after it is read as any other text)
        int last = char.IsHighSurrogate(text[start]) && start < slice.End ? start + 1 : start;
        processor.Inline = new EscapedKeywordInline
        {
            Reference = reference,
            Content = new StringSlice(text, start, last),
            Span = new SourceSpan(position, position + last - slice.Start),
            Line = line,
            Column = column,
            IsClosed = true
        };
        slice.Start = last + 1;
        return true;
    }

    /// <summary>Whether an opening bracket is before the place, with nothing but whitespace between them.</summary>
    private static bool IsAfterBracket(string text, int position)
    {
        do
            position--;
        while (position >= 0 && char.IsWhiteSpace(text[position]));
        return position >= 0 && text[position] == '<';
    }

    /// <summary>The path that starts at the place, and where all of the reference ends (the first character after it); null for none.</summary>
    private static (EntryReference, int End)? FindPath(string text, int start, int last, bool isInBrackets)
    {
        int end = start;
        while (end <= last && EntryReference.MayContain(text[end]))
            end++;

        if (isInBrackets)
            return AfterBracket(text, end, last) is { } after && EntryReference.ParsePath(text[start..end]) is { } inBrackets ? (inBrackets, after) : null;
        if (end <= last && !char.IsWhiteSpace(text[end]))
            return null;
        end = start + EntryReference.LengthWithoutPunctuation(text.AsSpan(start, end - start));
        return EntryReference.ParsePath(text[start..end]) is { } path ? (path, end) : null;
    }

    /// <summary>The same for a keyword that counts there.</summary>
    private static (EntryReference, int End)? FindKeyword(InlineProcessor processor, string text, StringSlice slice, int start, bool isInBrackets)
    {
        if (KeywordsOf(processor.Context) is not { } keywords || start > slice.End || !keywords.FirstCharacters.Contains(text[start]))
            return null;
        int end = start;
        while (end <= slice.End && !char.IsWhiteSpace(text[end]) && !(isInBrackets && text[end] == '>'))
            if (++end - start > MostKeywordCharacters)
                return null;

        int after;
        if (!isInBrackets)
            after = end = start + EntryReference.LengthWithoutPunctuation(text.AsSpan(start, end - start));
        else if (AfterBracket(text, end, slice.End) is { } afterBracket)
            after = afterBracket;
        else
            return null;

        (string keyword, ReferenceType? type) = EntryReference.SplitType(text[start..end]);
        return keyword != "" && keywords.Counts(processor.GetSourcePosition(slice.Start), keyword, isInBrackets)
            ? (new EntryReference(keyword, type, IsKeyword: true, isInBrackets), after) : null;
    }

    /// <summary>The first character after the closing bracket, if nothing but whitespace is before it.</summary>
    private static int? AfterBracket(string text, int from, int last)
    {
        int end = SkipWhiteSpace(text, from, last);
        return end <= last && text[end] == '>' ? end + 1 : null;
    }

    /// <summary>
    /// Whether only whitespace, or nothing, is before the reference. A backslash there was escaped itself (it would have made the reference
    /// ordinary text otherwise), so it is text that may be right before a reference.
    /// </summary>
    private static bool StandsAtStart(InlineProcessor processor, StringSlice slice)
    {
        // (The text may be a part of a longer one: what is before its start, such as the ">" of a quote, isn't before it)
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

    /// <summary>
    /// All references of the text, in order, and the keywords in it that a backslash makes ordinary text. Links to a path that have a type, and
    /// links to a keyword, are made references here.
    /// </summary>
    /// <param name="markdown">The text that the document was read from.</param>
    public static (List<ReferenceInline> References, List<EscapedKeyword> Escaped) ReferencesOf(MarkdownDocument document, string markdown, KeywordsInText? keywords)
    {
        List<ReferenceInline> references = [];
        List<EscapedKeyword> escaped = [];
        // (Listed first, as links are replaced)
        foreach (Inline inline in document.Descendants<Inline>().ToList())
        {
            if (inline is ReferenceInline reference)
                references.Add(reference);
            else if (inline is EscapedKeywordInline keyword)
                escaped.Add(new EscapedKeyword(keyword.Reference, keyword.Span.Start));
            else if (inline is LinkInline { IsImage: false, IsAutoLink: false } link && IsEscaped(link, markdown) is var isEscaped
                && ReferenceOf(link, keywords, isEscaped) is { } written)
            {
                if (isEscaped)
                {
                    // (Markdown itself has left out the backslash already, if it is one before punctuation)
                    if (link.Url is ['\\', ..])
                    {
                        link.Url = link.Url[1..];
                        if (link.Reference is { } definition)
                            definition.Url = link.Url;
                        escaped.Add(new EscapedKeyword(written, link.Reference?.Span.Start ?? link.Span.Start));
                    }
                    continue;
                }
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
        return (references, escaped);
    }

    /// <summary>Whether a backslash is written before the address of the link, which makes it an ordinary one.</summary>
    private static bool IsEscaped(LinkInline link, string markdown)
    {
        SourceSpan address = link.Reference?.UrlSpan ?? link.UrlSpan;
        if (address.Length <= 0 || address.Start < 0 || address.End >= markdown.Length)
            return false;
        int start = markdown[address.Start] == '<' ? address.Start + 1 : address.Start;
        return markdown[start] == '\\' && start < address.End && markdown[start + 1] != '\\';
    }

    /// <summary>What the link is a reference to, or would be without the backslash before it.</summary>
    private static EntryReference? ReferenceOf(LinkInline link, KeywordsInText? keywords, bool isEscaped)
    {
        if (string.IsNullOrEmpty(link.Url))
            return null;
        if (EntryReference.ParsePath(link.Url) is { } path)
            return path.Type is null ? null : path; // (a link as any other)
        (string keyword, ReferenceType? type) = EntryReference.SplitType(isEscaped && link.Url[0] == '\\' ? link.Url[1..] : link.Url);
        if (type is null && EntryReference.IsOwnPart(keyword))
            return null; // (a link within the page)
        return keyword != "" && keywords?.Counts(link.Reference?.Span.Start ?? link.Span.Start, keyword, false) == true
            ? new EntryReference(keyword, type, IsKeyword: true) : null;
    }
}
