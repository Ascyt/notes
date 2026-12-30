using Markdig.Helpers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Keywords;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>
/// Gives the text that keywords put in place their color (<c>inplaceColor</c>). It is a part of the text around it once that is parsed: a few
/// words of a paragraph, some rows of a table, or whole blocks.
/// </summary>
/// <param name="text">The whole text, with what is put in place in it.</param>
internal sealed class InplaceColors(string text, RenderingTime time)
{
    /// <summary>The class of what has a color of its own (markdown.scss).</summary>
    public const string Class = "reference-colored";

    /// <summary>Inlines with a color, which an element is put around.</summary>
    internal sealed class ColoredInline(KeywordColor color) : ContainerInline
    {
        public KeywordColor Color { get; } = color;
    }

    /// <summary>To be asked once the attributes that the text itself sets are cut down, as it adds some.</summary>
    public static void Apply(MarkdownDocument document, MarkdownSource source, RenderingTime time)
    {
        InplaceColors colors = new(source.Text, time);
        // (From the outside in: the color of what is inside counts there)
        foreach (ColoredExtent colored in source.Colors.OrderBy(colored => colored.Extent.Start).ThenByDescending(colored => colored.Extent.End))
            colors.ColorIn(document, colored);
    }

    private void ColorIn(ContainerBlock container, ColoredExtent colored)
    {
        foreach (Block block in container)
        {
            time.ThrowIfOver();
            if (block is LeafBlock { Inline: { } inlines })
                ColorIn(inlines, colored);
            else if (IsIn(block, colored.Extent))
                Color(block, colored.Color);
            else if (block is ContainerBlock inner)
                ColorIn(inner, colored);
        }
    }

    private static bool IsIn(MarkdownObject node, SectionExtent extent)
        => !node.Span.IsEmpty && node.Span.Start >= extent.Start && node.Span.End < extent.End;

    private static void Color(Block block, KeywordColor color)
    {
        string style = ReadableColors.Of(color).Style;
        // (The highlighting leaves out the attributes of a code block: SourcePositions.CodeBlockExtension)
        if (block is CodeBlock)
        {
            block.SetData(typeof(ReadableColors), ReadableColors.Of(color));
            return;
        }
        HtmlAttributes attributes = block.GetAttributes();
        attributes.AddClass(Class);
        _ = attributes.Properties?.RemoveAll(property => property.Key == "style");
        attributes.AddProperty("style", style);
    }

    /// <summary>Puts the inlines that are in the extent into one with the color, those next to each other together.</summary>
    private void ColorIn(ContainerInline container, ColoredExtent colored)
    {
        ColoredInline? around = null;
        for (Inline? inline = container.FirstChild; inline is not null;)
        {
            if (inline is LiteralInline literal)
                SplitAtEdges(literal, colored.Extent);
            Inline? next = inline.NextSibling;
            if (inline is not ColoredInline && IsIn(inline, colored.Extent))
            {
                if (around is null)
                {
                    around = new ColoredInline(colored.Color) { Span = inline.Span };
                    inline.InsertBefore(around);
                }
                inline.Remove();
                _ = around.AppendChild(inline);
                around.Span.End = inline.Span.End;
            }
            else
            {
                around = null;
                if (inline is ContainerInline inner)
                    ColorIn(inner, colored);
            }
            inline = next;
        }
    }

    /// <summary>A text that is only partly in the extent becomes one before, one in and one after it.</summary>
    private void SplitAtEdges(LiteralInline literal, SectionExtent extent)
    {
        foreach (int edge in (int[])[extent.End, extent.Start])
        {
            if (edge <= literal.Span.Start || edge > literal.Span.End || OffsetIn(literal, edge) is not { } offset)
                continue;
            StringSlice whole = literal.Content;
            literal.InsertAfter(new LiteralInline(new StringSlice(whole.Text, whole.Start + offset, whole.End))
            {
                Span = new SourceSpan(edge, literal.Span.End), Line = literal.Line, Column = literal.Column
            });
            literal.Content = new StringSlice(whole.Text, whole.Start, whole.Start + offset - 1);
            literal.Span = new SourceSpan(literal.Span.Start, edge - 1);
        }
    }

    /// <summary>
    /// Where in the literal the place in the text is, or null if it isn't written as it is shown. (It may be shorter than what is written, where
    /// the spaces next to a keyword were taken away.)
    /// </summary>
    private int? OffsetIn(LiteralInline literal, int position)
    {
        ReadOnlySpan<char> written = text.AsSpan(literal.Span.Start, literal.Span.Length), shown = literal.Content.AsSpan();
        int leftOut = written.StartsWith(shown) ? 0 : written.EndsWith(shown) ? written.Length - shown.Length : written.IndexOf(shown);
        int offset = position - literal.Span.Start - leftOut;
        return leftOut >= 0 && offset > 0 && offset < shown.Length ? offset : null;
    }

    /// <summary>Writes what is in the inline, in the color if there is one.</summary>
    public static void Write(HtmlRenderer renderer, ContainerInline inline, KeywordColor? color)
    {
        // (The description of an image has no elements)
        bool isColored = color is not null && renderer.EnableHtmlForInline;
        if (isColored)
            _ = renderer.Write($"<span style=\"{ReadableColors.Of(color!.Value).Style}\" class=\"{Class}\">");
        renderer.WriteChildren(inline);
        if (isColored)
            _ = renderer.Write("</span>");
    }

    public sealed class Renderer : HtmlObjectRenderer<ColoredInline>
    {
        protected override void Write(HtmlRenderer renderer, ColoredInline inline) => InplaceColors.Write(renderer, inline, inline.Color);
    }
}
