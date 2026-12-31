using System.Text;
using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.References;

namespace Notes.Features.Markdown.Rendering;

/// <summary>The text of Markdown without its markup (emphasis, links, code), as the preview shows it.</summary>
internal static class PlainText
{
    /// <summary>What changes a line of text. (No blocks: a "- " at its start is only text there.)</summary>
    private static readonly MarkdownPipeline LinePipeline = MakeLinePipeline();

    private static MarkdownPipeline MakeLinePipeline()
    {
        MarkdownPipelineBuilder builder = new MarkdownPipelineBuilder().DisableHtml().UseEmphasisExtras().UseEmojiAndSmiley(enableSmileys: false)
            .Use<EscapedWords>();
        _ = builder.BlockParsers.RemoveAll(parser => parser is not Markdig.Parsers.ParagraphBlockParser);
        return builder.Build();
    }

    public static string Of(ContainerInline markdown)
    {
        StringBuilder text = new();
        Add(markdown, text);
        return text.ToString().Trim();
    }

    private static void Add(ContainerInline markdown, StringBuilder text)
    {
        foreach (Inline inline in markdown)
            _ = inline switch
            {
                LiteralInline literal => text.Append(literal.Content),
                CodeInline code => text.Append(code.Content),
                MathInline math => text.Append(math.Delimiter, math.DelimiterCount).Append(math.Content).Append(math.Delimiter, math.DelimiterCount),
                AutolinkInline autolink => text.Append(autolink.Url),
                HtmlEntityInline entity => text.Append(entity.Transcoded),
                WrittenValueInline value => text.Append(value.Text),
                LineBreakInline => text.Append(' '),
                // (One that leads nowhere is shown with its type and brackets, which what is inside it doesn't have)
                ReferenceInline { Target: null, Written: { } written } => text.Append(written),
                ContainerInline container => AddInside(container, text),
                _ => text
            };
    }

    private static StringBuilder AddInside(ContainerInline container, StringBuilder text)
    {
        Add(container, text);
        return text;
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
