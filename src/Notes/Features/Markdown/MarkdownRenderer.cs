using System.Collections.Concurrent;
using System.Text;
using Markdig;
using Markdig.Extensions.Abbreviations;
using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.Mathematics;
using Markdig.Helpers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Editor;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown;

/// <summary>The HTML of a markdown file, and which scripts of the page it needs to be shown in full.</summary>
/// <param name="Html">What the preview shows.</param>
/// <param name="HasMath">Whether there is math (<c>$...$</c>, <c>$$...$$</c>), which KaTeX renders in the browser.</param>
/// <param name="HasDiagrams">Whether there are <c>mermaid</c> code blocks, which mermaid renders in the browser.</param>
/// <param name="HasAbbreviations">Whether there are abbreviations, which the page makes show what they stand for when tapped or focused.</param>
public sealed record RenderedMarkdown(string Html, bool HasMath, bool HasDiagrams, bool HasAbbreviations)
{
    /// <summary>
    /// The HTML of each block at the top of the text, in order (together <see cref="Html"/>): what the live preview compares, to send only the
    /// blocks that changed (<see cref="Preview.Live.PreviewChange.Between"/>).
    /// </summary>
    public IReadOnlyList<string> Blocks { get; init; } = [];

    /// <summary>The HTML of the values of each field, without its name, by the name of its section: what its card shows.</summary>
    public IReadOnlyDictionary<string, List<string>> FieldValues { get; init; } = new Dictionary<string, List<string>>();

    /// <summary>
    /// The version of what is shown, by which an open page tells whether it has the same (<see cref="Preview.Live.LivePreviews"/>). Not that of
    /// the text: what is shown also changes with the files put in place in it, and with where its references lead.
    /// </summary>
    public uint Version => FileVersions.Of(Html);
}

/// <summary>
/// Turns the text of a markdown file into the HTML its preview shows.
/// </summary>
/// <remarks>
/// A Markdown file is written by whoever may change it and read by everyone else, so what comes out must never be able to run a script
/// in the page: raw HTML is not allowed (it is shown as the text it is), links can only lead to places that can't run code
/// (<see cref="MarkdownLinks"/>), and the attributes markdown can set (<c>{#id .class}</c>) are cut down to the harmless ones
/// (<see cref="MarkdownAttributes"/>).
/// Markdig's own diagram extension is not used, as it writes the text of the block into the page unescaped: a <c>mermaid</c> block
/// stays an ordinary (escaped) code block, whose text the page hands to mermaid.
/// </remarks>
public static class MarkdownRenderer
{
    /// <summary>The language of a fenced code block that is a diagram.</summary>
    private const string DiagramLanguage = "mermaid";

    /// <summary>How many of <see cref="Pipelines"/> are kept, so that keywords that start with anything don't fill the memory.</summary>
    private const int MostPipelines = 100;

    /// <summary>What parses the texts, by the characters that keywords in them may start with. Most sites have one or two of them.</summary>
    private static readonly ConcurrentDictionary<string, MarkdownPipeline> Pipelines = new(StringComparer.Ordinal);

    private static MarkdownPipeline PipelineFor(KeywordsInText? keywords)
    {
        string firstCharacters = string.Concat((keywords?.FirstCharacters ?? []).Distinct().Order());
        if (Pipelines.TryGetValue(firstCharacters, out MarkdownPipeline? known))
            return known;
        MarkdownPipeline made = MakePipeline(firstCharacters);
        return Pipelines.Count < MostPipelines ? Pipelines.GetOrAdd(firstCharacters, made) : made;
    }

    /// <summary>What writes the HTML of a translation (<see cref="CommonMarkTranslator"/>): the same extensions, without what is only for the page.</summary>
    private static readonly MarkdownPipeline PlainHtmlPipeline = MakePipeline("", forThePage: false);

    private static MarkdownPipeline MakePipeline(string keywordStarts, bool forThePage = true)
    {
        MarkdownPipelineBuilder builder = new MarkdownPipelineBuilder()
            .DisableHtml()
            .UseAbbreviations()
            .UseAlertBlocks()
            .UseAutoIdentifiers()
            .UseAutoLinks()
            .UseCitations()
            .UseCustomContainers()
            .UseDefinitionLists()
            .UseEmojiAndSmiley(enableSmileys: false) // :joy: becomes an emoji, but :) stays as written
            .UseEmphasisExtras()
            .UseFigures()
            .UseFooters()
            .UseFootnotes()
            .UseGridTables()
            .UseListExtras()
            .Use<CountingLists>()
            .UseMathematics()
            .UsePipeTables()
            .UseSoftlineBreakAsHardlineBreak() // a line break in the text is one in the preview, as such text is written line by line
            .UseTaskLists();
        if (forThePage)
            _ = builder
                .Use<HighlightedCode>()
                .Use<SourcePositions.CodeBlockExtension>() // after the highlighting, whose output it puts into an element of its own
                .Use<MarkdownMedia>(); // an image that is a video or audio file gets a player
        return builder
            .Use<FieldsExtension>()
            .Use<EscapedWords>()
            .Use(new ReferenceExtension(keywordStarts)) // (before what else starts with "<")
            .UseGenericAttributes() // last, as Markdig asks
            .UsePreciseSourceLocation() // where references and links are, to put files in place and to tell which one a link is from
            .Use<RenderingTime.Extension>() // (asked before all other parsers, so added once they are there)
            .Build();
    }

    /// <param name="markdown">The text of the file.</param>
    /// <inheritdoc cref="Render(MarkdownSource, string, string, TimeSpan?, IReadOnlyDictionary{WrittenReference, ReferenceTarget?}?, IReadOnlyDictionary{string, ListDefinition}?)"/>
    public static RenderedMarkdown Render(string markdown, string siteHost, string rawQuery = "raw", TimeSpan? mostTime = null,
        IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null, IReadOnlyDictionary<string, ListDefinition>? lists = null)
        => Render(new MarkdownSource(markdown), siteHost, rawQuery, mostTime, references, lists);

    /// <param name="source">The text of the file, with what is put in place in it.</param>
    /// <param name="siteHost">The host the page is served from: links to it stay in the tab, links elsewhere open a new one.</param>
    /// <param name="rawQuery">What an image of the entries gets as its query, to load its bytes (of the state that is shown).</param>
    /// <param name="mostTime">How long it may take, or null for as long as it takes.</param>
    /// <param name="references">Where the references lead (as each is written, and in which directory), null for nowhere. One that isn't among them is
    /// ordinary text.</param>
    /// <param name="lists">The lists that files of the text are items of, by their directories: fields are shown by the titles they have there.</param>
    /// <param name="linksWithCard">The entries (virtual paths) whose card the ordinary links to them show the reader.</param>
    /// <exception cref="RenderingTookTooLongException">It took longer.</exception>
    /// <exception cref="ArgumentException">The text is nested too deeply for Markdig.</exception>
    /// <remarks>For a text someone else wrote, <see cref="MarkdownPreviews"/> is asked instead, which limits all that can go wrong here.</remarks>
    public static RenderedMarkdown Render(MarkdownSource source, string siteHost, string rawQuery = "raw", TimeSpan? mostTime = null,
        IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null, IReadOnlyDictionary<string, ListDefinition>? lists = null,
        IReadOnlySet<string>? linksWithCard = null)
    {
        RenderingTime time = new(mostTime ?? TimeSpan.MaxValue);
        MarkdownDocument document = Read(source, references, lists, time, out MarkdownPipeline pipeline);
        SourcePositions positions = new(source);
        bool hasMath = false, hasDiagrams = false, hasAbbreviations = false;
        foreach (MarkdownObject node in document.Descendants())
        {
            time.ThrowIfOver();
            if (node.TryGetAttributes() is { } attributes)
                MarkdownAttributes.Sanitize(attributes);

            switch (node)
            {
                case LinkInline link:
                    // (Written where the link is, or in its definition)
                    SourceFile writtenIn = source.PartAt(link.Reference?.Span.Start ?? link.Span.Start).File;
                    if (!link.IsImage && MarkdownLinks.EntryPathOf(link.Url, writtenIn.Directory) is { } linked && linksWithCard?.Contains(linked) == true)
                        link.GetAttributes().AddProperty("data-card", "true");
                    link.Url = MarkdownLinks.FromFile(link.Url, writtenIn);
                    link.Url = MarkdownLinks.SafeUrl(link.Url, link.IsImage, rawQuery);
                    if (!link.IsImage)
                        MarkdownLinks.MarkIfExternal(link, link.Url, siteHost);
                    break;
                case AutolinkInline autolink:
                    autolink.Url = MarkdownLinks.SafeUrl(autolink.Url, isImage: false);
                    MarkdownLinks.MarkIfExternal(autolink, autolink.Url, siteHost);
                    break;
                case CustomContainer container:
                    MarkdownAttributes.AddContainerClasses(container);
                    break;
                case MathInline or MathBlock:
                    hasMath = true;
                    break;
                // (The description of a field is shown as what an abbreviation stands for)
                case AbbreviationInline or FieldBlock { InList.Description: not null }:
                    hasAbbreviations = true;
                    break;
                case FencedCodeBlock code when string.Equals(code.Info, DiagramLanguage, StringComparison.OrdinalIgnoreCase):
                    hasDiagrams = true;
                    break;
            }

            if (node is Block block)
                positions.Mark(block);
        }

        InplaceColors.Apply(document, source, time);

        Dictionary<string, List<string>> fieldValues = new(StringComparer.Ordinal);
        IReadOnlyList<string> blocks = RenderBlocks(document, pipeline, time, fieldValues);
        return new RenderedMarkdown(string.Concat(blocks), hasMath, hasDiagrams, hasAbbreviations) { Blocks = blocks, FieldValues = fieldValues };
    }

    /// <summary>
    /// The text as Markdown for elsewhere (docs/usage/commonmark.md), read just as <see cref="Render(MarkdownSource, string, string, TimeSpan?,
    /// IReadOnlyDictionary{WrittenReference, ReferenceTarget?}?)"/> reads it.
    /// </summary>
    /// <param name="mostCharacters">How long the translation may get.</param>
    /// <returns>The translation, or null if it would be longer.</returns>
    /// <exception cref="RenderingTookTooLongException">It took longer than <paramref name="mostTime"/>.</exception>
    /// <exception cref="ArgumentException">The text is nested too deeply for Markdig.</exception>
    public static string? Translate(MarkdownSource source, FullAddresses addresses, TimeSpan mostTime, int mostCharacters,
        IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null)
    {
        RenderingTime time = new(mostTime);
        MarkdownDocument document = Read(source, references, lists: null, time, out _);
        return new CommonMarkTranslator(source, document, addresses, PlainHtmlPipeline, time).Translate(mostCharacters);
    }

    /// <summary>
    /// The plain text of the value of a field, with what the references in it show, or null for a value of several lines or none.
    /// </summary>
    /// <param name="source">The field alone, as it is written, with what is put in place in it.</param>
    /// <exception cref="RenderingTookTooLongException">It took longer than <paramref name="mostTime"/>.</exception>
    /// <exception cref="ArgumentException">The text is nested too deeply for Markdig.</exception>
    public static string? PlainValueOf(MarkdownSource source, TimeSpan mostTime, IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references,
        IReadOnlyDictionary<string, ListDefinition>? lists)
    {
        MarkdownDocument document = Read(source, references, lists, new RenderingTime(mostTime), out _);
        return document.Descendants<FieldBlock>().FirstOrDefault() is [ParagraphBlock { Inline: { } shown }] ? PlainText.Of(shown) : null;
    }

    /// <summary>Parses the text, and settles what depends on more than one place in it: the numbers of lists, the names of sections, the references, the values of items.</summary>
    private static MarkdownDocument Read(MarkdownSource source, IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references,
        IReadOnlyDictionary<string, ListDefinition>? lists, RenderingTime time, out MarkdownPipeline pipeline)
    {
        string markdown = source.Text;
        KeywordsInText? keywords = KeywordsInText.Among(references, source);
        pipeline = PipelineFor(keywords);
        MarkdownDocument document = Parse(source, pipeline, keywords, time);
        CountingLists.Count(document, markdown);
        MarkdownLists.SplitAtBlankLines(document, markdown, time);
        MarkdownSections.MakeNamesUnique(document);
        FieldsBlock.Group(document);
        ItemValues.ShowByType(document, source, lists);
        foreach (ReferenceInline reference in ReferenceParser.ReferencesOf(document, markdown, keywords))
        {
            ReferenceTarget? target = null;
            SourceFile file = source.PartAt(reference.TextPosition).File;
            reference.IsLookedUp = references?.TryGetValue(reference.Reference.In(file), out target) == true;
            reference.InField = ItemValues.FieldOf(reference);
            if (target is not null && reference.InField is { } inField && !ItemReferences.LeadsWhereItShould(target, inField, file.Directory))
                target = null;
            reference.Target = target;
            // (A link leads to the file in any case, but there is nothing to put in place)
            if (target is { LacksWhatIsPutInPlace: true } && reference.Type == ReferenceType.Inplace)
                reference.Target = null;
            if (reference is { Target: { } shown, InField: { } field })
                ShowAs(reference, reference.TextOr(ItemReferences.TitleOf(shown, field)));
            else if (reference.Target?.Keyword is { } keyword)
                ShowKeyword(reference, keyword);
            else
                ShowAs(reference, reference.TextOr(null));
        }
        ItemValues.ShowMissing(document, source, lists);
        return document;
    }

    private static MarkdownDocument Parse(MarkdownSource source, MarkdownPipeline pipeline, KeywordsInText? keywords, RenderingTime time)
    {
        MarkdownParserContext context = time.ToParserContext();
        ReferenceParser.SetKeywords(context, keywords);
        FieldsExtension.SetValues(context, source.Values);
        return Markdig.Markdown.Parse(source.Text, pipeline, context);
    }

    /// <summary>Shows the keyword as its configuration says.</summary>
    private static void ShowKeyword(ReferenceInline reference, KeywordDisplay keyword)
    {
        ShowAs(reference, reference.TextOr(keyword.Title));
        if (!keyword.IncludeWhitespace)
            SurroundingWhitespace.Remove(reference);
    }

    /// <param name="title">Null for what is written.</param>
    private static void ShowAs(ReferenceInline reference, string? title)
    {
        if (reference.IsOnlyValue)
        {
            reference.Clear();
            _ = reference.AppendChild(new LiteralInline(title!));
        }
        // (One with a text of its own, as a link has it, keeps that)
        else if (title is not null && reference.Written is not null && reference.FirstChild is LiteralInline shown)
            shown.Content = new StringSlice(title);
    }

    /// <inheritdoc cref="ReferencesIn(MarkdownSource, TimeSpan, KeywordsInText?)"/>
    public static (IReadOnlyList<FoundReference> References, IReadOnlyDictionary<string, IReadOnlyList<SectionExtent>> Sections,
        IReadOnlySet<string> Linked)
        ReferencesIn(string markdown, TimeSpan mostTime, KeywordsInText? keywords = null) => ReferencesIn(new MarkdownSource(markdown), mostTime, keywords);

    /// <summary>The references and the sections of the text, and the virtual paths that its ordinary links lead to.</summary>
    /// <param name="keywords">The keywords that count in it, or null for none.</param>
    /// <exception cref="RenderingTookTooLongException">It took longer than <paramref name="mostTime"/>.</exception>
    /// <exception cref="ArgumentException">The text is nested too deeply for Markdig.</exception>
    public static (IReadOnlyList<FoundReference> References, IReadOnlyDictionary<string, IReadOnlyList<SectionExtent>> Sections,
        IReadOnlySet<string> Linked)
        ReferencesIn(MarkdownSource source, TimeSpan mostTime, KeywordsInText? keywords = null)
    {
        RenderingTime time = new(mostTime);
        string markdown = source.Text;
        MarkdownDocument document = Parse(source, PipelineFor(keywords), keywords, time);
        MarkdownSections.MakeNamesUnique(document);
        return ([.. ReferenceParser.ReferencesOf(document, markdown, keywords).Select(reference =>
        {
            (int before, int after) = SurroundingWhitespace.LengthsOf(reference);
            return new FoundReference(reference.Reference, reference.TextPosition, reference.Span.Start, reference.Span.End + 1, before, after,
                !reference.IsInLink && IsWrittenAt(reference, markdown), FieldAround(reference, markdown));
        })], MarkdownSections.Of(document, markdown), LinkedIn(document, source));
    }

    private static HashSet<string> LinkedIn(MarkdownDocument document, MarkdownSource source)
        => document.Descendants<LinkInline>().Where(link => !link.IsImage)
            .Select(link => MarkdownLinks.EntryPathOf(link.Url, source.PartAt(link.Reference?.Span.Start ?? link.Span.Start).File.Directory))
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static FieldAround? FieldAround(ReferenceInline reference, string markdown)
    {
        ContainerInline? outermost = reference.Parent;
        while (outermost?.Parent is { } above)
            outermost = above;
        if (outermost?.ParentBlock is not { } block || MarkdownSections.AroundOf(block) is not { Written: var written })
            return null;
        // (In a file that is put in place as a value, it is as outside of a field)
        return written.IsPutIn ? null
            : new FieldAround(FieldValue.Of(written, markdown), !written.IsLonger && reference.Span.Start == written.Value.Start && reference.Span.End + 1 == written.Value.End);
    }

    /// <summary>Whether the reference is where it says to be. It always should: this is so that no mistake there cuts up a text.</summary>
    private static bool IsWrittenAt(ReferenceInline reference, string markdown)
    {
        int start = reference.Span.Start, length = reference.Span.Length;
        if (start < 0 || length <= 0 || start + length > markdown.Length)
            return false;
        ReadOnlySpan<char> there = markdown.AsSpan(start, length);
        return reference.Written is { } written ? there.SequenceEqual(written) : there[0] == '[' && there[^1] is ')' or ']';
    }

    /// <summary>
    /// The HTML of each block at the top, one after the other with the same renderer, which is what rendering the whole document does. Blocks
    /// that show nothing (the definitions of links) are left out.
    /// </summary>
    /// <param name="fieldValues">Gets what the fields have in it on its own (<see cref="RenderedMarkdown.FieldValues"/>).</param>
    private static List<string> RenderBlocks(MarkdownDocument document, MarkdownPipeline pipeline, RenderingTime time,
        Dictionary<string, List<string>> fieldValues)
    {
        using StringWriter writer = new();
        HtmlRenderer renderer = new(writer);
        pipeline.Setup(renderer);
        List<string> blocks = [];
        foreach (Block block in document)
        {
            time.ThrowIfOver();
            _ = renderer.Render(block);
            writer.Flush();
            StringBuilder written = writer.GetStringBuilder();
            if (written.Length > 0)
                blocks.Add(written.ToString());
            if (block is FieldsBlock fields)
                FieldsRenderer.AddValuesOf(fields, written, fieldValues);
            _ = written.Clear();
        }
        return blocks;
    }
}
