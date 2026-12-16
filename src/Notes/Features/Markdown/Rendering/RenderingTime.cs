using System.Diagnostics;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Notes.Features.Markdown.Rendering;

/// <summary>The text takes longer to render than it may (<see cref="RenderingTime"/>).</summary>
public sealed class RenderingTookTooLongException() : Exception("Rendering the markdown took too long.");

/// <summary>
/// How long one rendering may take. For some texts the time grows with the square of their length, so a small file could keep a processor
/// busy for minutes. Nothing can stop such work from outside: it looks at the time itself, as it gets on (<see cref="ThrowIfOver"/>).
/// </summary>
public sealed class RenderingTime(TimeSpan most)
{
    private readonly long _started = Stopwatch.GetTimestamp();

    public bool IsOver => Stopwatch.GetElapsedTime(_started) > most;

    public void ThrowIfOver()
    {
        if (IsOver)
            throw new RenderingTookTooLongException();
    }

    /// <summary>What the parser is given, so that <see cref="Extension"/> finds the time of this rendering.</summary>
    public MarkdownParserContext ToParserContext()
    {
        MarkdownParserContext context = new();
        context.Properties[typeof(RenderingTime)] = this;
        return context;
    }

    private static void Check(InlineProcessor processor)
        => (processor.Context?.Properties.GetValueOrDefault(typeof(RenderingTime)) as RenderingTime)?.ThrowIfOver();

    /// <summary>Looks at the time while the text is parsed: at every character that may be markup, and at every heading (for its id).</summary>
    public sealed class Extension : IMarkdownExtension
    {
        public void Setup(MarkdownPipelineBuilder pipeline)
        {
            pipeline.InlineParsers.Insert(0, new CheckingParser());
            if (pipeline.BlockParsers.Find<HeadingBlockParser>() is { } headings)
                headings.Closed += (_, block) =>
                {
                    if (block is LeafBlock heading)
                        heading.ProcessInlinesBegin += (processor, _) => Check(processor);
                };
        }

        public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
        {
        }
    }

    /// <summary>Parses nothing: it is only asked first, and leaves every character to the others.</summary>
    private sealed class CheckingParser : InlineParser
    {
        public CheckingParser() => OpeningCharacters = ['[', ']', '(', '!', '*', '_', '`', '<', '$', '{', '|', '~', '^', '&', ':', '"', '\n'];

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            Check(processor);
            return false;
        }
    }
}
