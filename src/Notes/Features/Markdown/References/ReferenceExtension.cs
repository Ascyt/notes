using System.Text.RegularExpressions;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax.Inlines;
using Notes.Features.Keywords;

namespace Notes.Features.Markdown.References;

/// <summary>References to other entries in the rendered markdown: found by <see cref="ReferenceParser"/>, shown as links.</summary>
/// <param name="firstCharacters">What the keywords start with that may be in the text (Markdig only asks at characters that are known before).</param>
internal sealed partial class ReferenceExtension(IEnumerable<char> firstCharacters) : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline) => pipeline.InlineParsers.Insert(0, new ReferenceParser(firstCharacters));

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer htmlRenderer)
            htmlRenderer.ObjectRenderers.Insert(0, new Renderer());
    }

    /// <summary>The end of an HTML element, which is written as a path in angle brackets is.</summary>
    [GeneratedRegex("^</[A-Za-z][A-Za-z0-9-]*>$")]
    private static partial Regex ClosingTag();

    private sealed class Renderer : HtmlObjectRenderer<ReferenceInline>
    {
        protected override void Write(HtmlRenderer renderer, ReferenceInline reference)
        {
            // HTML is shown as the text it is, rather than as a path that leads nowhere
            bool isOrdinaryText = !reference.IsLookedUp
                || (reference.Target is null && reference.Written is { } written && ClosingTag().IsMatch(written));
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

            _ = renderer.Write("<a href=\"").WriteEscapeUrl(target.Address).Write('"');
            if (target.HasCard && reference.Type == ReferenceType.Default)
                reference.GetAttributes().AddClass("reference");
            if (reference.PreviewColor is { } color)
            {
                // (One for each theme, as the page may change its theme: markdown.scss takes the one that counts)
                ReadableColors colors = ReadableColors.Of(color);
                reference.GetAttributes().AddClass("reference-colored");
                _ = renderer.Write($" style=\"--on-light:{colors.OnLight};--on-dark:{colors.OnDark}\"");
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
