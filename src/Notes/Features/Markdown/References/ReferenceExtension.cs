using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax.Inlines;
using Notes.Features.Keywords;

namespace Notes.Features.Markdown.References;

/// <summary>References to other entries in the rendered markdown: found by <see cref="ReferenceParser"/>, shown as links.</summary>
/// <param name="firstCharacters">What the keywords start with that may be in the text (Markdig only asks at characters that are known before).</param>
internal sealed class ReferenceExtension(IEnumerable<char> firstCharacters) : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline) => pipeline.InlineParsers.Insert(0, new ReferenceParser(firstCharacters));

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is not HtmlRenderer htmlRenderer)
            return;
        htmlRenderer.ObjectRenderers.Insert(0, new Renderer());
        htmlRenderer.ObjectRenderers.Insert(0, new InplaceColors.Renderer());
    }

    private sealed class Renderer : HtmlObjectRenderer<ReferenceInline>
    {
        protected override void Write(HtmlRenderer renderer, ReferenceInline reference)
        {
            // HTML is shown as the text it is, rather than as a path that leads nowhere
            bool isOrdinaryText = !reference.IsLookedUp
                || (reference.Target is null && reference.Written is { } written && ReferenceInline.IsClosingTag(written));
            // (The description of an image has no elements, and a link can't have another link in it)
            if (!renderer.EnableHtmlForInline || isOrdinaryText || reference.IsInLink)
            {
                if (reference.Target is null)
                    WriteAsWritten(renderer, reference);
                else
                    renderer.WriteChildren(reference);
                return;
            }

            if (reference.Target is not { } target)
            {
                _ = renderer.Write("<span class=\"reference-not-found\">");
                WriteAsWritten(renderer, reference);
                _ = renderer.Write("</span>");
                return;
            }

            if (reference.IsOnlyValue)
            {
                InplaceColors.Write(renderer, reference, reference.InplaceColor);
                return;
            }

            _ = renderer.Write("<a href=\"").WriteEscapeUrl(target.Address).Write('"');
            if (target.HasCard && reference.Type == ReferenceType.Default)
                reference.GetAttributes().AddClass("reference");
            else if (target.HasCard)
                reference.GetAttributes().AddProperty("data-card", "true"); // (as an ordinary link to it)
            if (reference.PreviewColor is { } color)
            {
                reference.GetAttributes().AddClass(InplaceColors.Class);
                _ = renderer.Write($" style=\"{ReadableColors.Of(color).Style}\"");
            }
            if (!string.IsNullOrEmpty(reference.Title))
                _ = renderer.Write(" title=\"").WriteEscape(reference.Title).Write('"');
            _ = renderer.WriteAttributes(reference).Write('>');
            renderer.WriteChildren(reference);
            _ = renderer.Write("</a>");
        }

        private static void WriteAsWritten(HtmlRenderer renderer, ReferenceInline reference)
        {
            if (reference.Written is { } written)
                _ = renderer.WriteEscape(written);
            else
                renderer.WriteChildren(reference);
        }
    }
}
