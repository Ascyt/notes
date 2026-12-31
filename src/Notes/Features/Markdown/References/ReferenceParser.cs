using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>
/// Finds the references in the text (docs/usage/references.md, How a reference is written). As a parser of Markdig it is never asked about
/// code, math or diagrams, nor about what a backslash made ordinary text (<see cref="EscapedWords"/>).
/// </summary>
internal sealed class ReferenceParser : InlineParser
{
    /// <summary>What is longer (up to the next whitespace) isn't looked at for a keyword, so that no text can make that slow.</summary>
    private const int MostKeywordCharacters = 1000;

    /// <param name="firstCharacters">What the keywords start with that may be in the text.</param>
    public ReferenceParser(IEnumerable<char> firstCharacters) => OpeningCharacters = [.. firstCharacters.Union(['/', '.', '<'])];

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
    /// All references of the text, in order. Links to a path that have a type, and links to a keyword, are made references here. A backslash
    /// before the address of any other is left out, as before a word.
    /// </summary>
    /// <param name="markdown">The text that the document was read from.</param>
    public static List<ReferenceInline> ReferencesOf(MarkdownDocument document, string markdown, KeywordsInText? keywords)
    {
        List<ReferenceInline> references = [];
        // (Listed first, as links are replaced)
        foreach (Inline inline in document.Descendants<Inline>().ToList())
        {
            if (inline is ReferenceInline reference)
                references.Add(reference);
            else if (inline is LinkInline { IsAutoLink: false } escaped && IsEscaped(escaped, markdown))
            {
                // (Markdown itself has left out the backslash already, if it is one before punctuation)
                if (escaped.Url is not ['\\', ..])
                    continue;
                escaped.Url = escaped.Url[1..];
                if (escaped.Reference is { } definition)
                    definition.Url = escaped.Url;
            }
            else if (inline is LinkInline { IsImage: false, IsAutoLink: false } link && ReferenceOf(link, keywords) is { } written)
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

    /// <summary>Whether a backslash is written before the address of the link, which makes it an ordinary one.</summary>
    private static bool IsEscaped(LinkInline link, string markdown)
    {
        SourceSpan address = link.Reference?.UrlSpan ?? link.UrlSpan;
        if (address.Length <= 0 || address.Start < 0 || address.End >= markdown.Length)
            return false;
        int start = markdown[address.Start] == '<' ? address.Start + 1 : address.Start;
        return markdown[start] == '\\' && start < address.End && markdown[start + 1] != '\\';
    }

    /// <summary>What the link is a reference to, or null.</summary>
    private static EntryReference? ReferenceOf(LinkInline link, KeywordsInText? keywords)
    {
        if (string.IsNullOrEmpty(link.Url))
            return null;
        if (EntryReference.ParsePath(link.Url) is { } path)
            return path.Type is null ? null : path; // (a link as any other)
        (string keyword, ReferenceType? type) = EntryReference.SplitType(link.Url);
        if (type is null && EntryReference.IsOwnPart(keyword))
            return null; // (a link within the page)
        return keyword != "" && keywords?.Counts(link.Reference?.Span.Start ?? link.Span.Start, keyword, false) == true
            ? new EntryReference(keyword, type, IsKeyword: true) : null;
    }
}
