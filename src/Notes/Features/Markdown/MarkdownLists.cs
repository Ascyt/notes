using System.Globalization;
using Markdig.Syntax;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown;

/// <summary>
/// Lists as they are written in plain text: a blank line between two items ends the list and starts another one right after it, instead of making the
/// whole list loose (every item a paragraph, all equally far apart) as CommonMark says. So that
/// <code>
/// - a
/// - b
///
/// - c
/// </code>
/// shows a and b close together, then a gap, then c. A list is only loose (paragraphs) if one of its items holds a blank line itself.
/// </summary>
internal static class MarkdownLists
{
    /// <param name="markdown">The text the document was parsed from, where the blank lines are.</param>
    public static void SplitAtBlankLines(MarkdownDocument document, string markdown, RenderingTime time)
    {
        // (A list taken apart here gets new lists next to it, which need nothing more)
        foreach (ListBlock list in document.Descendants<ListBlock>().ToList())
        {
            time.ThrowIfOver();
            Split(list, markdown);
        }
    }

    private static void Split(ListBlock list, string markdown)
    {
        // The items after a blank line go into a list of their own, right after the one before. (All at once: moving the rest of them on for each
        // blank line would take forever in a long list)
        Block[] items = [.. list];
        int[] starts = [0, .. Enumerable.Range(1, Math.Max(0, items.Length - 1)).Where(i => HasBlankLineBetween(markdown, items[i - 1], items[i]))];
        if (starts.Length > 1)
        {
            ContainerBlock parent = list.Parent!;
            int index = parent.IndexOf(list);
            list.Clear();
            for (int part = 0; part < starts.Length; part++)
            {
                Block[] itemsOfPart = items[starts[part]..(part + 1 < starts.Length ? starts[part + 1] : items.Length)];
                ListBlock current = part == 0 ? list : NewListLike(list, (ListItemBlock)itemsOfPart[0]);
                foreach (Block item in itemsOfPart)
                    current.Add(item);
                current.Span = new SourceSpan(part == 0 ? list.Span.Start : itemsOfPart[0].Span.Start, itemsOfPart[^1].Span.End);
                current.IsLoose = HasLooseItem(current, markdown);
                if (part > 0)
                    parent.Insert(index + part, current);
            }
            return;
        }

        list.IsLoose = HasLooseItem(list, markdown);
    }

    /// <summary>An empty list of the same kind, whose numbers go on from the item it starts with.</summary>
    private static ListBlock NewListLike(ListBlock list, ListItemBlock first)
        => new(list.Parser!)
        {
            BulletType = list.BulletType,
            IsOrdered = list.IsOrdered,
            OrderedDelimiter = list.OrderedDelimiter,
            DefaultOrderedStart = list.DefaultOrderedStart,
            OrderedStart = list.IsOrdered ? first.Order.ToString(CultureInfo.InvariantCulture) : null,
            Line = first.Line,
            Column = first.Column
        };

    /// <summary>Whether an item holds a blank line between two of its blocks (e.g. two paragraphs), which makes the list loose.</summary>
    private static bool HasLooseItem(ListBlock list, string markdown)
        => list.OfType<ListItemBlock>().Any(item => Enumerable.Range(1, Math.Max(0, item.Count - 1))
            .Any(i => HasBlankLineBetween(markdown, item[i - 1], item[i])));

    /// <summary>Whether a line with nothing but spaces (and the ">" of a quote around the list) lies between the end of what is written in one block and the start of the next.</summary>
    private static bool HasBlankLineBetween(string markdown, Block before, Block after)
    {
        int from = Math.Clamp(EndOfContent(before) + 1, 0, markdown.Length);
        int to = Math.Clamp(after.Span.Start, from, markdown.Length);

        // A blank line is one that starts after a line break and ends at the next, with only whitespace (or \r) and ">" in between
        bool afterLineBreak = false, onlyWhitespace = true;
        for (int i = from; i < to; i++)
        {
            char character = markdown[i];
            if (character == '\n')
            {
                if (afterLineBreak && onlyWhitespace)
                    return true;
                afterLineBreak = true;
                onlyWhitespace = true;
            }
            else if (!char.IsWhiteSpace(character) && character != '>')
                onlyWhitespace = false;
        }

        return false;
    }

    /// <summary>
    /// Where what is written in the block ends: a list item (or any container) also takes in the blank lines after it, as more of it could
    /// follow them, so it ends where its last block does.
    /// </summary>
    private static int EndOfContent(Block block)
        => block is ContainerBlock { Count: > 0 } container ? EndOfContent(container[^1]) : block.Span.End;
}
