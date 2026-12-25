using Markdig.Renderers.Html;
using Markdig.Syntax;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Markdown.Rendering;

/// <summary>What is in a section of a text: from the line after its heading to where the next section begins, or a value of a field.</summary>
/// <param name="End">The first character after it.</param>
public sealed record SectionExtent(int Start, int End);

/// <summary>The sections of a markdown file: its headings and what is below them, and its fields (docs/usage/viewing-and-editing.md, Sections).</summary>
internal static class MarkdownSections
{
    private const int HighestLevel = 6;

    /// <summary>
    /// Gives a heading whose name is taken already (by a name set for another one, which Markdig doesn't look at) one with a number, so that the
    /// link to each heading leads to that heading. The fields of one name get theirs the same way, all of them the same. Those of a file that is
    /// put in place as a value are other fields than those around it, and get what is left.
    /// </summary>
    public static void MakeNamesUnique(MarkdownDocument document)
    {
        HashSet<string> taken = new(StringComparer.Ordinal);
        Dictionary<string, int> lastNumbers = new(StringComparer.Ordinal); // (so that many of the same name don't take forever)
        Dictionary<(FieldBlock?, string), string> fieldNames = [];
        List<(FieldBlock Field, FieldBlock Around)> inValues = [];
        HashSet<string> shownFields = new(StringComparer.Ordinal);
        foreach (MarkdownObject node in document.Descendants())
        {
            if (node is FieldBlock field)
            {
                if (AroundOf(field) is { } around)
                    inValues.Add((field, around));
                else
                    NameField(field, null);
                continue;
            }
            if (node.TryGetAttributes() is not { Id: { } id } attributes || taken.Add(id) || node is not HeadingBlock)
                continue;
            attributes.Id = FreeName(id);
        }
        foreach ((FieldBlock field, FieldBlock around) in inValues)
            NameField(field, around);

        void NameField(FieldBlock field, FieldBlock? around)
        {
            if (!fieldNames.TryGetValue((around, field.Key), out string? name))
                fieldNames[(around, field.Key)] = name = taken.Add(field.Key) ? field.Key : FreeName(field.Key);
            field.SectionName = name;
            // (An empty one isn't in the page, so the first with a value is where the section starts there)
            if (field.HasValue && shownFields.Add(name))
                field.GetAttributes().Id = name;
        }

        string FreeName(string name)
        {
            int number = lastNumbers.GetValueOrDefault(name);
            string free;
            do
                free = $"{name}-{++number}";
            while (!taken.Add(free));
            lastNumbers[name] = number;
            return free;
        }
    }

    /// <summary>The field whose value the block is in, or null.</summary>
    public static FieldBlock? AroundOf(Block block)
    {
        for (ContainerBlock? around = block.Parent; around is not null; around = around.Parent)
            if (around is FieldBlock field)
                return field;
        return null;
    }

    /// <summary>What is in each section, by its name (after <see cref="MakeNamesUnique"/>): one part, or each value of a field.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<SectionExtent>> Of(MarkdownDocument document, string markdown)
    {
        Dictionary<string, IReadOnlyList<SectionExtent>> sections = new(StringComparer.Ordinal);
        foreach (IGrouping<string, FieldBlock> values in document.Descendants<FieldBlock>().GroupBy(field => field.SectionName!))
            sections[values.Key] = [.. values.Where(field => field.HasValue).Select(field => field.Written.Value)];
        foreach (ContainerBlock container in document.Descendants<ContainerBlock>().Prepend(document))
        {
            // From the last one up: where the next heading of each level (or a higher one) begins, up to which a section goes
            int end = container switch
            {
                MarkdownDocument => markdown.Length,
                FieldBlock field => field.Written.Value.End,
                _ => Math.Min(container.Span.End + 1, markdown.Length)
            };
            int[] nextStarts = [.. Enumerable.Repeat(end, HighestLevel + 1)];
            for (int i = container.Count - 1; i >= 0; i--)
            {
                if (container[i] is not HeadingBlock heading)
                    continue;
                int start = Math.Min(AfterLine(markdown, heading.Span.End), nextStarts[heading.Level]);
                if (heading.TryGetAttributes()?.Id is { } name)
                    _ = sections.TryAdd(name, [new SectionExtent(start, nextStarts[heading.Level])]);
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
