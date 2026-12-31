using System.Globalization;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Notes.Features.Markdown.Rendering;

/// <summary>
/// Leaves out a backslash at the start of a word, which makes the word ordinary text (docs/usage/references.md, Writing it as text). Markdown
/// itself only does so before punctuation. It doesn't matter whether the word would be anything else, so that it can be written without knowing.
/// </summary>
internal sealed class EscapedWords : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline) => pipeline.InlineParsers.Insert(0, new Parser());

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer) { }

    private sealed class Parser : InlineParser
    {
        public Parser() => OpeningCharacters = ['\\'];

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            string text = slice.Text;
            int start = slice.Start + 1;
            if (start > slice.End || text[start].IsAsciiPunctuation() || char.IsWhiteSpace(text[start]) || !IsAtStartOfWord(processor, slice))
                return false;

            int position = processor.GetSourcePosition(slice.Start, out int line, out int column);
            // (Only its first character: what is after it is read as any other text, but is nothing without it)
            int last = char.IsHighSurrogate(text[start]) && start < slice.End ? start + 1 : start;
            processor.Inline = new EscapedWordInline
            {
                Content = new StringSlice(text, start, last),
                Span = new SourceSpan(position, position + last - slice.Start),
                Line = line,
                Column = column,
                IsClosed = true
            };
            slice.Start = last + 1;
            return true;
        }

        /// <summary>
        /// Whether nothing is before it that it would be in the middle of: <c>C:\word</c> keeps its backslash. Backslashes before it are text, as
        /// one of them was escaped by the other.
        /// </summary>
        private static bool IsAtStartOfWord(InlineProcessor processor, StringSlice slice)
        {
            // (The text may be a part of a longer one: what is before its start, such as the ">" of a quote, isn't before it)
            if (processor.Root?.FirstChild is null)
                return true;
            int before = slice.Start - 1;
            while (before >= 0 && slice.Text[before] == '\\')
                before--;
            return before < 0 || char.IsWhiteSpace(slice.Text[before]) || slice.Text[before] is '"' or '\'' or '<' or '*' or '_' or '~' or '=' or '|'
                || char.GetUnicodeCategory(slice.Text[before]) is UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation;
        }
    }
}

/// <summary>The start of a word that a backslash makes ordinary text: the backslash, which isn't shown, and the character after it.</summary>
internal sealed class EscapedWordInline : LiteralInline;
