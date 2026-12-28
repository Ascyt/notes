using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Notes.Features.Markdown.Rendering;

/// <summary>The text of Markdown without its markup (emphasis, links, code), as the preview shows it.</summary>
internal static class PlainText
{
    /// <summary>What changes a line of text. (No blocks: a "- " at its start is only text there.)</summary>
    private static readonly MarkdownPipeline LinePipeline = MakeLinePipeline();

    private static MarkdownPipeline MakeLinePipeline()
    {
        MarkdownPipelineBuilder builder = new MarkdownPipelineBuilder().DisableHtml().UseEmphasisExtras().UseEmojiAndSmiley(enableSmileys: false);
        _ = builder.BlockParsers.RemoveAll(parser => parser is not Markdig.Parsers.ParagraphBlockParser);
        return builder.Build();
    }

    public static string Of(ContainerInline markdown)
    {
        StringBuilder text = new();
        foreach (Inline inline in markdown.Descendants<Inline>())
        {
            _ = inline switch
            {
                LiteralInline literal => text.Append(literal.Content),
                CodeInline code => text.Append(code.Content),
                AutolinkInline autolink => text.Append(autolink.Url),
                HtmlEntityInline entity => text.Append(entity.Transcoded),
                LineBreakInline => text.Append(' '),
                _ => text
            };
        }
        return text.ToString().Trim();
    }

    /// <summary>The same of one line of Markdown, or the line itself if it can't be parsed.</summary>
    public static string OfLine(string line)
    {
        try
        {
            return Markdig.Markdown.Parse(line, LinePipeline).FirstOrDefault() is LeafBlock { Inline: { } inline } ? Of(inline) : line;
        }
        catch (Exception)
        {
            return line; // (nested too deeply)
        }
    }
}
