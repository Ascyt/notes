using System.Globalization;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Notes.Features.Keywords;
using Notes.Features.Markdown.References;

namespace Notes.Features.Markdown.Rendering;

/// <summary>
/// Marks the blocks of the rendered markdown with where they start in the text (line and column, both counted from 1), so that the
/// preview can open the editor there (markdown-edit-here.ts). Those that start in a file that is put in place get other attributes, with the
/// address of that file: everything else that goes by the lines (what the live preview sends, the scrolling) is about the file of the page.
/// </summary>
/// <param name="source">The text the blocks were parsed from.</param>
internal sealed class SourcePositions(MarkdownSource source)
{
    public const string LineAttribute = "data-source-line", ColumnAttribute = "data-source-column";
    public const string InplaceFileAttribute = "data-inplace-file", InplaceLineAttribute = "data-inplace-line", InplaceColumnAttribute = "data-inplace-column";

    /// <summary>Blocks the parser made up itself (such as the list of footnotes) have no place in the text and get nothing.</summary>
    public void Mark(Block block)
    {
        if (block.Span.IsEmpty || block.Span.Start < 0)
            return;

        SourcePlace place = source.PlaceOf(block.Span.Start);
        // The highlighting leaves out the attributes of a code block, so it gets them on an element around it instead (CodeBlockExtension)
        if (block is CodeBlock)
            block.SetData(typeof(SourcePlace), place);
        else
            AddTo(block.GetAttributes(), place);
    }

    private static void AddTo(HtmlAttributes attributes, SourcePlace place)
    {
        bool isInplace = place.File.Address is not null;
        if (isInplace)
            attributes.AddProperty(InplaceFileAttribute, place.File.Address!);
        attributes.AddProperty(isInplace ? InplaceLineAttribute : LineAttribute, place.Line.ToString(CultureInfo.InvariantCulture));
        attributes.AddProperty(isInplace ? InplaceColumnAttribute : ColumnAttribute, place.Column.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Puts a code block whose place in the text is known into a <c>div</c> that says where that is.</summary>
    public sealed class CodeBlockExtension : IMarkdownExtension
    {
        public void Setup(MarkdownPipelineBuilder pipeline)
        {
        }

        public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
        {
            if (renderer is not HtmlRenderer htmlRenderer)
                return;
            ObjectRendererCollection renderers = htmlRenderer.ObjectRenderers;
            int index = renderers.FindIndex(candidate => candidate.Accept(htmlRenderer, typeof(FencedCodeBlock)));
            if (index >= 0)
                renderers[index] = new PositionedCodeBlockRenderer(renderers[index]);
        }
    }

    private sealed class PositionedCodeBlockRenderer(IMarkdownObjectRenderer codeBlockRenderer) : HtmlObjectRenderer<CodeBlock>
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock block)
        {
            if (block.GetData(typeof(SourcePlace)) is not SourcePlace place)
            {
                codeBlockRenderer.Write(renderer, block);
                return;
            }

            HtmlAttributes attributes = new();
            AddTo(attributes, place);
            // (Of one that is put in place with a color: InplaceColors)
            if (block.GetData(typeof(ReadableColors)) is ReadableColors colors)
            {
                attributes.AddClass(InplaceColors.Class);
                attributes.AddProperty("style", colors.Style);
            }
            renderer.Write("<div").WriteAttributes(attributes).Write('>');
            codeBlockRenderer.Write(renderer, block);
            renderer.EnsureLine().WriteLine("</div>");
        }
    }
}
