using System.Text;
using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Media;

namespace Notes.Features.Markdown.CommonMark;

/// <summary>
/// The HTML of a block that neither CommonMark nor GitHub's Markdown has a way to write (a definition list, a list with letters, a table made of
/// lines), without anything that only means something on the pages of the app.
/// </summary>
internal sealed class CommonMarkHtml(MarkdownSource source, FullAddresses addresses, MarkdownPipeline pipeline)
{
    /// <summary>
    /// The lines of it. None of them is blank, as that would end the HTML in the middle: a blank line of code is written as the character it is.
    /// </summary>
    public IEnumerable<string> LinesOf(Block block)
    {
        foreach (MarkdownObject node in block.Descendants().Prepend(block))
            Prepare(node);

        using StringWriter writer = new() { NewLine = "\n" };
        HtmlRenderer renderer = new(writer);
        pipeline.Setup(renderer);
        renderer.ObjectRenderers.Insert(0, new AsWritten<MathInline>(math => $"${math.Content}$"));
        renderer.ObjectRenderers.Insert(0, new AsWritten<MathBlock>(math => $"$$\n{math.Lines}\n$$"));
        renderer.ObjectRenderers.Insert(0, new AsWritten<FootnoteLink>(link => $"[{link.Footnote.Label}]"));
        _ = renderer.Render(block);
        writer.Flush();

        StringBuilder line = new();
        foreach (string written in writer.ToString().TrimEnd().ReplaceLineEndings("\n").Split('\n'))
        {
            _ = line.Append(written);
            if (string.IsNullOrWhiteSpace(written))
            {
                _ = line.Append("&#10;");
                continue;
            }
            yield return line.ToString();
            _ = line.Clear();
        }
    }

    private void Prepare(MarkdownObject node)
    {
        if (node.TryGetAttributes() is { } attributes)
        {
            // Only a name that is written in the file: the others are made for the page
            if (attributes.Span.Length <= 0)
                attributes.Id = null;
            _ = attributes.Classes?.RemoveAll(name => !name.StartsWith("language-", StringComparison.Ordinal));
            attributes.Properties = null;
        }

        switch (node)
        {
            case LinkInline link:
                SourceFile file = source.PartAt(link.Reference?.Span.Start ?? link.Span.Start).File;
                if (link.IsImage && MarkdownMedia.KindOf(link.Url) is MediaKind.Video or MediaKind.Audio)
                    link.IsImage = false;
                link.Url = addresses.Of(link.Url ?? "", link.IsImage, file);
                break;
            case AutolinkInline autolink:
                autolink.Url = MarkdownLinks.SafeUrl(autolink.Url, isImage: false);
                break;
            case ReferenceInline { Target: { } target } reference:
                // (Without the file it shows and a color, it is a link as any other)
                reference.Target = target with
                {
                    Address = addresses.OfEntry(target.Address), ShownFile = null, HasCard = false,
                    Keyword = target.Keyword is { } keyword ? keyword with { PreviewColor = null, InplaceColor = null } : null
                };
                break;
            case ReferenceInline reference:
                reference.IsLookedUp = false; // (text, rather than text in red)
                break;
        }
    }

    /// <summary>Writes something as it is in Markdown, which the scripts of other sites know in HTML as well.</summary>
    private sealed class AsWritten<T>(Func<T, string> text) : HtmlObjectRenderer<T> where T : MarkdownObject
    {
        protected override void Write(HtmlRenderer renderer, T node) => renderer.WriteEscape(text(node));
    }
}
