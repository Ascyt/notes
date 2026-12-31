using System.Globalization;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Abbreviations;
using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.Emoji;
using Markdig.Extensions.Figures;
using Markdig.Extensions.Footers;
using Markdig.Extensions.Tables;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Media;

namespace Notes.Features.Markdown.CommonMark;

/// <summary>
/// Writes a text as Markdown that other apps understand (docs/usage/commonmark.md, "What it is translated to"). Only what means something else
/// there is changed, at its place in the text: everything else stays exactly as it was written.
/// </summary>
/// <param name="document">The text as it is rendered: with its lists split and counted, and its references looked up.</param>
/// <param name="htmlPipeline">Writes the HTML of what has no other way.</param>
internal sealed partial class CommonMarkTranslator(MarkdownSource source, MarkdownDocument document, FullAddresses addresses,
    MarkdownPipeline htmlPipeline, RenderingTime time)
{
    /// <summary>The kinds of GitHub's alerts, by the names of boxes here.</summary>
    private static readonly Dictionary<string, string> Alerts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["note"] = "NOTE", ["info"] = "NOTE", ["tip"] = "TIP", ["important"] = "IMPORTANT", ["warning"] = "WARNING", ["caution"] = "CAUTION",
        ["danger"] = "CAUTION"
    };

    private readonly string _text = source.Text;
    private readonly SourceEdits _edits = new(source.Text);
    private readonly CommonMarkHtml _html = new(source, addresses, htmlPipeline);

    /// <summary>The definitions of addresses that images use, which need the bytes there.</summary>
    private readonly HashSet<LinkReferenceDefinition> _usedByImages = [.. document.Descendants<LinkInline>()
        .Where(link => link is { IsImage: true, Reference: not null } && !IsPlayed(link)).Select(link => link.Reference!)];

    /// <returns>The translation, or null if it would be longer than <paramref name="mostCharacters"/>.</returns>
    public string? Translate(int mostCharacters)
    {
        // First what goes into the start of lines, which whatever adds a line needs to know. (From the outside in, as the blocks come)
        foreach (Block block in document.Descendants<Block>())
        {
            time.ThrowIfOver();
            if (block is ListItemBlock item && IsWithoutNumber(item))
                WriteNumber(item);
            else if (block is CustomContainer box)
                QuoteLinesOf(box);
        }
        VisitAll(document);
        RemoveAbbreviationDefinitions();
        return _edits.Apply(mostCharacters, time);
    }

    // ---- Blocks

    private void VisitAll(ContainerBlock container)
    {
        foreach (Block block in container)
            Visit(block);
    }

    private void Visit(Block block)
    {
        time.ThrowIfOver();
        switch (block)
        {
            case ListBlock { IsOrdered: true, BulletType: not '1' } or DefinitionList:
            case Table when _text[block.Span.Start] == '+':
                WriteAsHtml(block);
                return;
            case ListBlock list:
                SeparateFromListBefore(list);
                break;
            case Figure figure:
                WriteCaptions(figure);
                break;
            case FooterBlock footer:
                WriteAsSmall(footer);
                break;
            case FieldsBlock fields:
                FieldsTranslation.Write(fields, _edits);
                break;
            case LinkReferenceDefinition definition:
                WriteAddress(definition.Url, definition.UrlSpan, _usedByImages.Contains(definition), definition.Span.Start);
                return;
        }

        if (block is not CustomContainer)
            WriteName(block);
        if (block is ContainerBlock container)
            VisitAll(container);
        else if (block is LeafBlock { Inline: { } inlines })
            VisitAll(inlines, isInTable: block.Parent is TableCell);
    }

    /// <summary>"{#name}" goes, with an anchor of that name before the block.</summary>
    private void WriteName(Block block)
    {
        if (block.TryGetAttributes() is not { Span: { Length: > 0 } written } attributes || written.End >= _text.Length || _text[written.Start] != '{')
            return;
        int start = written.Start;
        while (start > block.Span.Start && _text[start - 1] is ' ' or '\t')
            start--;
        _edits.Delete(start, written.End + 1);
        // (Without a name written, it is the one made from the text)
        if (string.IsNullOrEmpty(attributes.Id) || !_text.AsSpan(written.Start, written.Length).Contains('#'))
            return;

        string anchor = $"<a id=\"{MarkdownEscapes.Attribute(attributes.Id)}\"></a>";
        int blockStart = block.Span.Start;
        if (_edits.IsFirstInLine(blockStart))
            _edits.Insert(blockStart, (_edits.IsLineBeforeBlank(blockStart) ? "" : _edits.NewLineAt(blockStart)) + anchor + _edits.BlankLineAt(blockStart));
        // Right after the marker of a list item there is no line before it
        else if ((block as LeafBlock)?.Inline?.FirstChild is { } first)
            _edits.Insert(first.Span.Start, anchor);
    }

    private void WriteAsHtml(Block block)
    {
        int start = block.Span.Start, end = _edits.LineEndOf(EndOf(block));
        _edits.Replace(start, end, string.Join(_edits.NewLineAt(start), _html.LinesOf(block))
            + (_edits.IsLineAfterBlank(end) ? "" : _edits.NewLineAt(start).TrimEnd(' '))); // (HTML goes on up to a blank line)
    }

    private bool IsWithoutNumber(ListItemBlock item) => item.Parent is ListBlock { IsOrdered: true, BulletType: '1' } && _text[item.Span.Start] == '.';

    /// <summary>". " gets its number. What else is in the item moves in as far as that is longer, so that it stays in it.</summary>
    private void WriteNumber(ListItemBlock item)
    {
        string number = item.Order.ToString(CultureInfo.InvariantCulture);
        int start = item.Span.Start, end = EndOf(item), column = start - _edits.LineStartOf(start);
        _edits.WidenMarker(start, number + ".");
        for (int line = _edits.NextLineOf(start); line < end; line = _edits.NextLineOf(line))
        {
            int position = line + column;
            // (Not a blank line, nor one that only goes on with the text, without the indent)
            if (position < _edits.LineEndOf(line) && _text[position] is ' ' or '\t' && _text.AsSpan(line, column).IndexOfAnyExcept(" \t>") < 0)
                _edits.InsertAtLineStart(position, new string(' ', number.Length));
        }
    }

    /// <summary>
    /// Two lists after each other are one that was split at a blank line (<see cref="MarkdownLists"/>). Elsewhere they would be one, all of it
    /// spread out, so a comment goes between them.
    /// </summary>
    private void SeparateFromListBefore(ListBlock list)
    {
        int index = list.Parent!.IndexOf(list);
        if (index > 0 && list.Parent[index - 1] is ListBlock before && before.IsOrdered == list.IsOrdered && before.BulletType == list.BulletType
            && before.OrderedDelimiter == list.OrderedDelimiter)
            _edits.Insert(list.Span.Start, "<!-- -->" + _edits.BlankLineAt(list.Span.Start));
    }

    /// <summary>A box (":::warning") is a quote elsewhere: an alert, if there is one of its kind.</summary>
    private void QuoteLinesOf(CustomContainer box)
    {
        int start = box.Span.Start, column = start - _edits.LineStartOf(start);
        bool isClosed = box.ClosingFencedCharCount > 0;
        int lastLine = _edits.LineStartOf(Math.Min(box.Span.End, _text.Length));

        // (One right after a quote would go on with it)
        int index = box.Parent!.IndexOf(box);
        string opening = index > 0 && box.Parent[index - 1] is QuoteBlock && !_edits.IsLineBeforeBlank(start) ? _edits.NewLineAt(start) : "";
        _edits.Replace(start, _edits.LineEndOf(start), opening + (Alerts.GetValueOrDefault(box.Info ?? "") is { } alert ? $"> [!{alert}]" : ">"));

        int end = isClosed ? lastLine : EndOf(box);
        for (int line = _edits.NextLineOf(start); line < end; line = _edits.NextLineOf(line))
        {
            time.ThrowIfOver();
            int position = line, lineEnd = _edits.LineEndOf(line);
            while (position < line + column && position < lineEnd && _text[position] is ' ' or '\t' or '>')
                position++;
            // (What is written further left than the box, or is blank, still has to be in what the box is in)
            _edits.InsertAtLineStart(position, new string(' ', line + column - position) + (position == lineEnd ? ">" : "> "));
        }
        if (isClosed)
            RemoveLastLine(box, lastLine + _text.AsSpan(lastLine).IndexOf(':'));
    }

    /// <summary>
    /// Takes away the line that ends the block. A blank one stays where what comes next would go on with the block otherwise, but not before
    /// the next item of a list, which it would spread out.
    /// </summary>
    private void RemoveLastLine(Block block, int fence)
    {
        bool isBeforeItem = block.Parent is ListItemBlock { Parent: ListBlock list } item && item[^1] == block && list[^1] != item;
        if (isBeforeItem || _edits.IsLineAfterBlank(fence))
            _edits.DeleteLine(fence);
        else
            _edits.Delete(fence, _edits.LineEndOf(fence));
    }

    /// <summary>The caption of an image goes into a paragraph of its own, in italics. The lines of "^^^" around it go.</summary>
    private void WriteCaptions(Figure figure)
    {
        int first = figure.Span.Start, last = _edits.LineStartOf(figure.Span.End);
        last += _text.AsSpan(last).IndexOf('^');
        foreach (int fence in new[] { first, last }.Distinct())
        {
            int lineEnd = _edits.LineEndOf(fence);
            FigureCaption? caption = figure.OfType<FigureCaption>().FirstOrDefault(caption => caption.Span.Start >= fence && caption.Span.Start < lineEnd
                && caption.Inline?.FirstChild is not null);
            if (caption is null)
            {
                if (fence == last)
                    RemoveLastLine(figure, fence);
                else if (_edits.IsFirstInLine(fence))
                    _edits.DeleteLine(fence);
                else
                    _edits.Delete(fence, lineEnd);
                continue;
            }
            _edits.Replace(fence, caption.Span.Start, fence == last && last != first ? _edits.NewLineAt(fence) : "");
            _edits.Surround(caption.Span.Start, caption.Span.End + 1, "*", "*");
            if (fence == first || !_edits.IsLineAfterBlank(fence))
                _edits.Insert(lineEnd, _edits.NewLineAt(fence).TrimEnd(' '));
        }
    }

    /// <summary>"^^ text" is small print.</summary>
    private void WriteAsSmall(FooterBlock footer)
    {
        int end = EndOf(footer);
        for (int line = _edits.LineStartOf(footer.Span.Start); line < end; line = _edits.NextLineOf(line))
            if (FooterMarker().Match(_text, line, _edits.LineEndOf(line) - line) is { Success: true, Groups: [_, { } marker] })
                _edits.Delete(marker.Index, marker.Index + marker.Length);
        foreach (ParagraphBlock paragraph in footer.OfType<ParagraphBlock>())
            _edits.Surround(paragraph.Span.Start, paragraph.Span.End + 1, "<small>", "</small>");
    }

    [GeneratedRegex(@"\G[ \t>]*(\^\^[ \t]?)")]
    private static partial Regex FooterMarker();

    /// <summary>
    /// The lines that say what an abbreviation stands for, which each place it is in has itself now. They are no blocks of the document, which
    /// only knows what they say.
    /// </summary>
    private void RemoveAbbreviationDefinitions()
    {
        if (document.GetAbbreviations() is not { Count: > 0 } abbreviations)
            return;
        // (In code they are text)
        List<SourceSpan> texts = [.. document.Descendants<LeafBlock>().Where(leaf => leaf.Span.Length > 0).Select(leaf => leaf.Span).OrderBy(span => span.Start)];
        int next = 0;
        foreach (Match definition in AbbreviationDefinition().Matches(_text))
        {
            time.ThrowIfOver();
            while (next < texts.Count && texts[next].End < definition.Index)
                next++;
            if ((next == texts.Count || texts[next].Start > definition.Index) && abbreviations.ContainsKey(definition.Groups[1].Value))
                _edits.Delete(definition.Index, _edits.NextLineOf(definition.Index));
        }
    }

    [GeneratedRegex(@"^ {0,3}\*\[([^\]\r\n]+)\]:", RegexOptions.Multiline)]
    private static partial Regex AbbreviationDefinition();

    /// <summary>The first character after what is written in the block (a container also takes in the blank lines after it).</summary>
    private int EndOf(Block block)
        => block is ContainerBlock { Count: > 0 } and not CustomContainer and not Table && ((ContainerBlock)block)[^1] is { Span.Length: > 0 } last
            ? EndOf(last) : Math.Min(block.Span.End + 1, _text.Length);

    // ---- What is in a line

    private void VisitAll(ContainerInline container, bool isInTable)
    {
        foreach (Inline inline in container)
            Visit(inline, isInTable);
    }

    /// <summary>What a word would be elsewhere without the backslash before it, up to where one keeps it from that.</summary>
    [GeneratedRegex(@"\G(?:\d{1,9}(?=[.)](?:\s|$))|(?:https?|ftp|mailto)(?=:)|www(?=\.))", RegexOptions.IgnoreCase)]
    private static partial Regex ListNumberOrLink();

    private void Visit(Inline inline, bool isInTable)
    {
        time.ThrowIfOver();
        int start = inline.Span.Start, end = inline.Span.End + 1;
        if (start < 0 || end <= start || end > _text.Length)
            return; // (made by Markdig, such as the way back from a footnote)

        switch (inline)
        {
            case EmojiInline emoji: // (which is a literal, too)
                _edits.Replace(start, end, emoji.Content.ToString());
                break;
            case EscapedWordInline: // (its backslash means nothing there)
                _edits.Delete(start, start + 1);
                if (ListNumberOrLink().Match(_text, start + 1) is { Success: true } other)
                    _edits.Insert(other.Index + other.Length, "\\");
                KeepHtmlAsText(start + 1, end);
                break;
            case LiteralInline:
                KeepHtmlAsText(start, end);
                break;
            case LineBreakInline:
                WriteLineBreak(end);
                break;
            case CodeInline when isInTable:
                // (There, a "|" ends the cell also in code)
                for (int i = start; i < end; i++)
                    if (_text[i] == '|' && _text[i - 1] != '\\')
                        _edits.Insert(i, "\\");
                break;
            case AbbreviationInline { Abbreviation: { } abbreviation }:
                // (In a table, Markdig counts from before the spaces)
                int label = _text.IndexOf(abbreviation.Label!, start, StringComparison.Ordinal);
                if (label >= 0 && label <= end)
                {
                    _edits.Surround(label, label + abbreviation.Label!.Length,
                        $"<abbr title=\"{MarkdownEscapes.Attribute(abbreviation.Text.ToString())}\">", "</abbr>");
                    KeepHtmlAsText(label, label + abbreviation.Label.Length);
                }
                break;
            case AutolinkInline autolink when MarkdownLinks.SafeUrl(autolink.Url, isImage: false) == "":
                _edits.Insert(start, "\\");
                break;
            case ReferenceInline reference:
                WriteReference(reference, isInTable);
                break;
            case LinkInline { IsAutoLink: false } link:
                WriteLink(link, isInTable);
                break;
            case EmphasisInline emphasis:
                if (ElementOf(emphasis) is { } element)
                {
                    int length = emphasis.DelimiterCount;
                    _edits.Replace(start, start + length, element == "" ? "" : $"<{element}>");
                    _edits.Replace(end - length, end, element == "" ? "" : $"</{element}>");
                }
                VisitAll(emphasis, isInTable);
                break;
            case ContainerInline container and not LinkInline:
                VisitAll(container, isInTable);
                break;
        }
    }

    private void KeepHtmlAsText(int start, int end)
    {
        for (int i = start; i < end; i++)
            if (_text[i] == '<' && MarkdownEscapes.StartsHtml(_text, i))
                _edits.Insert(i, "\\");
    }

    /// <summary>The element for markup that isn't known elsewhere, "" for one that shows nothing, null for what stays.</summary>
    private static string? ElementOf(EmphasisInline emphasis) => (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
    {
        ('+', 2) => "ins",
        ('=', 2) => "mark",
        ('~', 1) => "sub",
        ('^', 1) => "sup",
        ('"', 2) => "cite",
        (':', 2) => "",
        _ => null
    };

    /// <summary>A line break would be a space, unless a backslash or two spaces are before it already.</summary>
    /// <param name="end">The first character after the line break.</param>
    private void WriteLineBreak(int end)
    {
        int lineEnd = end - 1;
        if (lineEnd > 0 && _text[lineEnd] == '\n' && _text[lineEnd - 1] == '\r')
            lineEnd--;
        ReadOnlySpan<char> before = _text.AsSpan(0, lineEnd);
        if (!before.EndsWith("\\") && !before.EndsWith("  "))
            _edits.Insert(lineEnd, "\\");
    }

    private void WriteReference(ReferenceInline reference, bool isInTable)
    {
        int start = reference.Span.Start, end = reference.Span.End + 1;
        string? address = reference is { Target: { } target, IsInLink: false, IsOnlyValue: false } ? addresses.OfEntry(target.Address) : null;

        if (reference.Written is { } written)
        {
            // (Its keyword may be shown as something else, which is inside it then)
            string shown = reference.Target is not null && reference.FirstChild is LiteralInline literal ? literal.Content.ToString() : written;
            string text = MarkdownEscapes.Text(shown, isInTable);
            if (reference is { Target.Keyword.IncludeWhitespace: false })
            {
                while (reference.PreviousSibling is LiteralInline && start > 0 && _text[start - 1] is ' ' or '\t')
                    start--;
                while (reference.NextSibling is LiteralInline && end < _text.Length && _text[end] is ' ' or '\t')
                    end++;
            }
            _edits.Replace(start, end, address is null ? text : $"[{text}]({address})");
            return;
        }

        if (reference.IsOnlyValue)
        {
            _edits.Replace(start, end, MarkdownEscapes.Text(reference.Target!.Value!, isInTable));
            return;
        }

        // Written as a link: only its address changes, or all but its text goes
        int textEnd = reference.LastChild is { } last ? Math.Max(start + 1, last.Span.End + 1) : start + 1;
        textEnd = _text.IndexOf(']', textEnd, end - textEnd) is var bracket and >= 0 ? bracket : textEnd;
        if (address is null)
        {
            _edits.Delete(start, start + 1);
            _edits.Delete(textEnd, end);
        }
        else
        {
            string title = string.IsNullOrEmpty(reference.Title) ? ""
                : $" \"{MarkdownEscapes.Text(reference.Title, isInTable).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
            _edits.Replace(textEnd, end, $"]({address}{title})");
        }
        VisitAll(reference, isInTable);
    }

    private void WriteLink(LinkInline link, bool isInTable)
    {
        if (IsPlayed(link))
        {
            // A link to it, with something to click on
            _edits.Delete(link.Span.Start, link.Span.Start + 1);
            if (link.FirstChild is null)
                _edits.Insert(link.Span.Start + 2, MarkdownEscapes.Text(NameIn(link.Url!), isInTable));
        }
        if (link.Reference is null)
            WriteAddress(link.Url, link.UrlSpan, link.IsImage && !IsPlayed(link), link.Span.Start);
        VisitAll(link, isInTable);
    }

    private static bool IsPlayed(LinkInline link) => link.IsImage && MarkdownMedia.KindOf(link.Url) is MediaKind.Video or MediaKind.Audio;

    private static string NameIn(string url)
    {
        int end = url.IndexOfAny(['?', '#']);
        string path = end < 0 ? url : url[..end];
        return Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
    }

    /// <param name="writtenAt">Where the link or definition is, which says which file it is from.</param>
    private void WriteAddress(string? url, SourceSpan span, bool isImage, int writtenAt)
    {
        if (string.IsNullOrEmpty(url) || span.Length <= 0 || span.End >= _text.Length)
            return;
        string full = addresses.Of(url, isImage, source.PartAt(writtenAt).File);
        // (A backslash before it is left out in any case)
        if (full != url || _text.AsSpan(span.Start).TrimStart('<').StartsWith("\\"))
            _edits.Replace(span.Start, span.End + 1, full == "" ? "<>" : full);
    }
}
