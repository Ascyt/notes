using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.Figures;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.Fields;

/// <summary>Fields (<c>name:: value</c>, docs/usage/fields.md) in the rendered markdown.</summary>
internal sealed class FieldsExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        pipeline.BlockParsers.Insert(0, new FieldParser());
        pipeline.InlineParsers.Insert(0, new WrittenAsTextParser());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer htmlRenderer)
        {
            htmlRenderer.ObjectRenderers.AddIfNotAlready<FieldsRenderer>();
            htmlRenderer.ObjectRenderers.AddIfNotAlready<ItemValues.Renderer>();
        }
    }

    /// <summary>What the parser of a text is given, so that the files that are put in place as values are taken as such.</summary>
    public static void SetValues(MarkdownParserContext context, IReadOnlyList<SectionExtent> values) => context.Properties[typeof(SectionExtent)] = values;

    /// <summary>The fields of the text that is being parsed, looked for once.</summary>
    private static WrittenFields FieldsOf(BlockProcessor processor)
    {
        MarkdownDocument document = processor.Document;
        if (document.GetData(typeof(WrittenFields)) is WrittenFields known)
            return known;
        WrittenFields found = new(processor.Line.Text, processor.Context?.Properties.GetValueOrDefault(typeof(SectionExtent)) as IReadOnlyList<SectionExtent>);
        document.SetData(typeof(WrittenFields), found);
        return found;
    }

    /// <summary>Makes a <see cref="FieldBlock"/> of each field at the outermost level (<see cref="EndWhatIsBefore"/>).</summary>
    private sealed class FieldParser : BlockParser
    {
        public override BlockState TryOpen(BlockProcessor processor)
        {
            if (processor.Line.Start != processor.CurrentLineStartPosition
                || FieldsOf(processor).At(processor.Line.Start) is not { } written || !EndWhatIsBefore(processor, written))
                return BlockState.None;

            FieldBlock field = new(this, written) { Line = processor.LineIndex, Span = new SourceSpan(written.Start, written.End - 1) };
            processor.NewBlocks.Push(field);
            if (written.IsLonger)
                return BlockState.ContinueDiscard;

            (int start, int end) = (written.Value.Start, written.Value.End);
            if (start < end)
            {
                // (Not parsed as blocks: "1. April" is no list here)
                ParagraphBlock value = new() { Line = field.Line, Column = start - written.Start, Span = new SourceSpan(start, end - 1), IsOpen = false };
                StringSlice slice = new(processor.Line.Text, start, end - 1);
                value.AppendLine(ref slice, value.Column, value.Line, start, processor.TrackTrivia);
                field.Add(value);
            }
            return BlockState.BreakDiscard;
        }

        /// <summary>
        /// Closes what the line would go on with otherwise (a footnote, a definition), as a field is at the outermost level. False if it is in
        /// something whose lines have no indent, which it can't end. In a file that is put in place as a value, the outermost level is that value.
        /// </summary>
        private static bool EndWhatIsBefore(BlockProcessor processor, WrittenField written)
        {
            List<Block> open = [];
            for (ContainerBlock? container = processor.CurrentContainer; container is not (null or MarkdownDocument); container = container.Parent)
            {
                if (container is FieldBlock { Written: { IsPutIn: true } around } && written.Start < around.Value.End)
                    break;
                // (A list or a quote that the line doesn't go on with isn't open any more)
                if (container is { IsOpen: true } and (CustomContainer or Figure or FieldBlock))
                    return false;
                if (container.IsOpen)
                    open.Add(container);
            }
            // (Each by itself: the group that footnotes are in isn't known to the processor)
            foreach (Block block in open)
                processor.Close(block);
            return true;
        }

        public override BlockState TryContinue(BlockProcessor processor, Block block)
            => processor.CurrentLineStartPosition < ((FieldBlock)block).Written.Value.End ? BlockState.Continue : BlockState.BreakDiscard;
    }

    /// <summary>Leaves out the backslash that keeps a line from being a field.</summary>
    private sealed class WrittenAsTextParser : InlineParser
    {
        public WrittenAsTextParser() => OpeningCharacters = ['\\'];

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            int position = processor.GetSourcePosition(slice.Start, out int line, out int column);
            if (processor.Document.GetData(typeof(WrittenFields)) is not WrittenFields fields || !fields.IsWrittenAsText(position))
                return false;
            _ = slice.NextChar();
            processor.Inline = new FieldAsTextInline
            {
                Content = new StringSlice(slice.Text, slice.Start, slice.Start),
                Span = new SourceSpan(position, position + 1),
                Line = line,
                Column = column,
                IsClosed = true
            };
            _ = slice.NextChar();
            return true;
        }
    }
}

/// <summary>The start of a line that a backslash keeps from being a field: the backslash, which isn't shown, and what comes after it.</summary>
internal sealed class FieldAsTextInline : LiteralInline;
