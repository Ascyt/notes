using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ColorCode;
using ColorCode.Common;
using ColorCode.Compilation;
using ColorCode.Parsing;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace Notes.Features.Markdown.Rendering;

/// <summary>
/// Highlights the code blocks of the languages ColorCode knows, with classes that markdown.scss colors in every theme. Any other block stays
/// a plain one, and so does what would take too long to highlight (<see cref="MostTime"/>).
/// </summary>
/// <remarks>
/// Each block has a formatter of its own. ColorCode's keeps what it writes to in itself, so one that is shared by renderings running at
/// the same time writes the code of one file into the page of another.
/// </remarks>
public sealed class HighlightedCode : IMarkdownExtension
{
    /// <summary>How long highlighting all of the code of a file may take; the blocks after that stay plain.</summary>
    private static readonly TimeSpan MostTime = TimeSpan.FromSeconds(1);

    /// <summary>How long a single match may take: one that finds nothing looks through all of the code again from every character.</summary>
    private static readonly TimeSpan MostTimePerMatch = TimeSpan.FromMilliseconds(500);

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        // (Called for each rendering, whose renderer it is)
        if (renderer is HtmlRenderer html && html.ObjectRenderers.FindExact<CodeBlockRenderer>() is { } plain)
            _ = html.ObjectRenderers.Replace<CodeBlockRenderer>(new Renderer(plain));
    }

    private sealed class Renderer(CodeBlockRenderer plain) : HtmlObjectRenderer<CodeBlock>
    {
        private TimeSpan _left = MostTime;

        protected override void Write(HtmlRenderer renderer, CodeBlock block)
        {
            if (block is FencedCodeBlock fenced && LanguageOf(fenced) is { } language && Highlight(block.Lines.ToString(), language) is { } html)
                _ = renderer.Write(html);
            else
                plain.Write(renderer, block);
        }

        /// <summary>The HTML of the code, or null if it took too long.</summary>
        private string? Highlight(string code, ILanguage language)
        {
            if (_left <= TimeSpan.Zero)
                return null;

            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                return new HtmlClassFormatter(null, new TimedParser(new RenderingTime(_left))).GetHtmlString(code, language);
            }
            catch (Exception e) when (e is RegexMatchTimeoutException or RenderingTookTooLongException)
            {
                // The rest would most likely take as long
                _left = TimeSpan.Zero;
                return null;
            }
            finally
            {
                _left -= System.Diagnostics.Stopwatch.GetElapsedTime(started);
            }
        }
    }

    /// <summary>The language the block names (<c>```csharp</c>, also <c>```language-csharp</c>), if it is one that is known.</summary>
    private static ILanguage? LanguageOf(FencedCodeBlock block)
    {
        const string prefix = "language-";
        string name = block.Info ?? "";
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            name = name[prefix.Length..];
        return name == "" ? null : Languages.FindById(name);
    }

    /// <summary>ColorCode's parser, which looks at the time at every match it finds.</summary>
    private sealed class TimedParser(RenderingTime time) : ILanguageParser
    {
        private static readonly LanguageParser Parser = new(new TimedCompiler(), new KnownLanguages());

        public void Parse(string sourceCode, ILanguage language, Action<string, IList<Scope>> parseHandler)
            => Parser.Parse(sourceCode, language, (code, scopes) =>
            {
                time.ThrowIfOver();
                parseHandler(code, scopes);
            });
    }

    /// <summary>Compiles the languages as ColorCode does, but with a limit for how long a match may take. Each is compiled once.</summary>
    private sealed class TimedCompiler : ILanguageCompiler
    {
        private readonly LanguageCompiler _compiler = new([], new ReaderWriterLockSlim());
        private readonly ConcurrentDictionary<string, CompiledLanguage> _compiled = new();

        public CompiledLanguage Compile(ILanguage language)
            => _compiled.GetOrAdd(language.Id, _ =>
            {
                CompiledLanguage compiled = _compiler.Compile(language);
                return new CompiledLanguage(compiled.Id, compiled.Name,
                    new Regex(compiled.Regex.ToString(), compiled.Regex.Options, MostTimePerMatch), compiled.Captures);
            });
    }

    /// <summary>The languages inside others (the scripts and styles of an HTML page): all that ColorCode has.</summary>
    private sealed class KnownLanguages : ILanguageRepository
    {
        public IEnumerable<ILanguage> All => Languages.All;
        public ILanguage FindById(string languageId) => Languages.FindById(languageId);
        public void Load(ILanguage language) => throw new NotSupportedException();
    }
}
