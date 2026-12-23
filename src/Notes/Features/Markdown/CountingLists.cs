using Markdig;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Notes.Features.Markdown;

/// <summary>
/// Numbered lists written without their numbers, as a dot and a space (docs/usage/writing-markdown.md, "Numbers that count themselves"): each
/// item is one more than the one before it in its list.
/// </summary>
internal sealed class CountingLists : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
        => pipeline.BlockParsers.FindExact<ListBlockParser>()?.ItemParsers.AddIfNotAlready<DotItemParser>();

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    /// <summary>Gives the items without a number theirs. Before the lists are split at blank lines, which goes by the numbers.</summary>
    public static void Count(MarkdownDocument document, string markdown)
    {
        foreach (ListBlock list in document.Descendants<ListBlock>().Where(list => list.IsOrdered))
        {
            for (int i = 1; i < list.Count; i++)
            {
                ListItemBlock item = (ListItemBlock)list[i];
                if (item.Span.Start >= 0 && item.Span.Start < markdown.Length && markdown[item.Span.Start] == '.')
                    item.Order = ((ListItemBlock)list[i - 1]).Order + 1;
            }
        }
    }

    /// <summary>A dot with a space after it, as an item of the same list as "1. " is.</summary>
    private sealed class DotItemParser : OrderedListItemParser
    {
        public DotItemParser() => OpeningCharacters = ['.'];

        public override bool TryParse(BlockProcessor state, char pendingBulletType, out ListInfo result)
        {
            result = default;
            if (state.PeekChar(1) is not (' ' or '\t'))
                return false;
            _ = state.NextChar();
            result = new ListInfo('1', "1", '.', "1");
            return true;
        }
    }
}
