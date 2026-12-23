using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace Notes.Features.Markdown.Rendering;

/// <summary>What is in a section of a text: from the line after its heading to where the next section begins.</summary>
/// <param name="End">The first character after it.</param>
public sealed record SectionExtent(int Start, int End);

/// <summary>The sections of a markdown file: its headings and what is below them (docs/usage/viewing-and-editing.md, Sections).</summary>
internal static class MarkdownSections
{
    private const int HighestLevel = 6;

    /// <summary>
    /// Gives a heading whose name is taken already (by a name set for another one, which Markdig doesn't look at) one with a number, so that the
    /// link to each heading leads to that heading.
    /// </summary>
    public static void MakeNamesUnique(MarkdownDocument document)
    {
        HashSet<string> taken = new(StringComparer.Ordinal);
        Dictionary<string, int> lastNumbers = new(StringComparer.Ordinal); // (so that many of the same name don't take forever)
        foreach (MarkdownObject node in document.Descendants())
        {
            if (node.TryGetAttributes() is not { Id: { } id } attributes || taken.Add(id) || node is not HeadingBlock)
                continue;
            int number = lastNumbers.GetValueOrDefault(id);
            string free;
            do
                free = $"{id}-{++number}";
            while (!taken.Add(free));
            lastNumbers[id] = number;
            attributes.Id = free;
        }
    }

    /// <summary>What is in each section, by its name (after <see cref="MakeNamesUnique"/>).</summary>
    public static IReadOnlyDictionary<string, SectionExtent> Of(MarkdownDocument document, string markdown)
    {
        Dictionary<string, SectionExtent> sections = new(StringComparer.Ordinal);
        foreach (ContainerBlock container in document.Descendants<ContainerBlock>().Prepend(document))
        {
            // From the last one up: where the next heading of each level (or a higher one) begins, up to which a section goes
            int end = container == document ? markdown.Length : Math.Min(container.Span.End + 1, markdown.Length);
            int[] nextStarts = [.. Enumerable.Repeat(end, HighestLevel + 1)];
            for (int i = container.Count - 1; i >= 0; i--)
            {
                if (container[i] is not HeadingBlock heading)
                    continue;
                int start = Math.Min(AfterLine(markdown, heading.Span.End), nextStarts[heading.Level]);
                if (heading.TryGetAttributes()?.Id is { } name)
                    _ = sections.TryAdd(name, new SectionExtent(start, nextStarts[heading.Level]));
                for (int level = heading.Level; level <= HighestLevel; level++)
                    nextStarts[level] = LineOf(markdown, heading.Span.Start);
            }
        }
        return sections;
    }

    /// <summary>The start of the line the character is on (what is before it there, such as the ">" of a quote, belongs to it).</summary>
    private static int LineOf(string text, int position) => text.AsSpan(0, position).LastIndexOfAny('\r', '\n') + 1;

    /// <summary>The start of the line after the one the character is on.</summary>
    private static int AfterLine(string text, int position)
    {
        int end = text.AsSpan(position).IndexOfAny('\r', '\n');
        if (end < 0)
            return text.Length;
        end += position;
        return text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
    }
}
