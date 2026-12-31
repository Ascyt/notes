using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notes.Features.Helpers;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Preview;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown;

/// <summary>
/// Renders the markdown files for their readers (<see cref="MarkdownRenderer"/>) within limits, as a file is written by someone else than who
/// waits for it: how large it is, how long it takes, and how many are rendered at once. What can't be rendered is shown as its source, below
/// why, so that it stays readable and can be repaired in the editor.
/// </summary>
/// <param name="resolver">Finds where the references in a text lead for its reader. Without it, they are ordinary text.</param>
/// <param name="inplace">Puts files in place in a text. Without it, their references are links.</param>
/// <param name="items">Finds the lists that the files are items of. Without it, fields are shown by their names.</param>
public sealed partial class MarkdownPreviews(LimitsConfig limits, MarkdownTexts texts, ILogger<MarkdownPreviews> logger, ReferenceResolver? resolver = null,
    InplaceFiles? inplace = null, ItemsInText? items = null) : IDisposable
{
    /// <summary>How long one file may take: far longer than any that isn't made to be slow.</summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How many different paths and keywords of one text are looked up. Far more than any file mentions that isn't made to keep the disk busy.
    /// </summary>
    public const int MostPaths = 1000;

    private readonly RenderingQueue _queue = new();

    /// <summary>
    /// What a rendering depends on: the text (by its hash) and the files its parts are from, where it is shown, where its references lead for
    /// the reader, which links show them a card, and the lists the files are items of. Readers for whom any of them leads elsewhere never share one.
    /// </summary>
    private sealed record Key(string SourceHash, string SiteHost, string RawQuery, string References, string Lists, string LinksWithCard);

    /// <summary>The same for a translation, in which the addresses are full ones.</summary>
    private sealed record TranslationKey(string SourceHash, string PageAddress, string RawQuery, string References);

    /// <summary>A text with the files put in place in it, and where its references lead for the reader (null if it has none).</summary>
    private sealed record PreparedText(MarkdownSource Source, IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? References)
    {
        public string SourceHash => HashOf((Source.Text, Source.Parts, Source.Values, Source.Colors));
        public string ReferencesHash => References is null ? "" : HashOf(References.ToList());

        /// <summary>The entries that its ordinary links show the reader a card of.</summary>
        public IReadOnlySet<string> LinksWithCard { get; init; } = new HashSet<string>();
    }

    /// <summary>For <see cref="ReferencesIn"/>, which depends on the text, and where there are keywords on which count in which part of it.</summary>
    private sealed record ReferencesKey(string TextHash, string Keywords);

    /// <summary>
    /// <see cref="MarkdownRenderer.Render"/>, or the source of the text where it can't be rendered. Asked in the request of the reader (or with
    /// their unlocks, see <see cref="Passwords.PasswordLocks.WithUnlocks"/>), as where the references lead depends on it.
    /// </summary>
    public async Task<RenderedMarkdown> RenderAsync(string markdown, MarkdownPage page)
    {
        if (Encoding.UTF8.GetByteCount(markdown) > limits.MaxRenderedMarkdownBytes)
            return AsSource(markdown, "too-large", texts.TooLargeToRender(ByteSizes.Format(limits.MaxRenderedMarkdownBytes)));
        if (await PrepareAsync(markdown, page) is not { } prepared)
            return TooSlow(markdown);

        IReadOnlyDictionary<string, ListDefinition>? lists = items?.DefinitionsFor(prepared.Source, page);
        Key key = new(prepared.SourceHash, page.SiteHost.ToLowerInvariant(), page.RawQuery, prepared.ReferencesHash,
            lists is { Count: > 0 } ? HashOf(lists) : "", HashOf(prepared.LinksWithCard.Order(StringComparer.Ordinal).ToList()));
        return await _queue.DoOnceAsync(key, prepared.Source.Text.Length, () => Render(markdown, prepared, page, lists));
    }

    /// <summary>
    /// The text as Markdown for elsewhere (docs/usage/commonmark.md), or why there is none. Asked in the request of the reader, as <see
    /// cref="RenderAsync"/> is, and within the same limits.
    /// </summary>
    /// <param name="siteAddress">The full address of the site (<c>https://notes.example</c>), for the links.</param>
    public async Task<MarkdownTranslation> TranslateAsync(string markdown, MarkdownPage page, string siteAddress)
    {
        if (Encoding.UTF8.GetByteCount(markdown) > limits.MaxRenderedMarkdownBytes)
            return MarkdownTranslation.None(texts.TooLargeToTranslate(ByteSizes.Format(limits.MaxRenderedMarkdownBytes)));
        if (await PrepareAsync(markdown, page with { ShowsFieldsByLists = false }) is not { } prepared)
            return MarkdownTranslation.None(texts.TooSlowToTranslate);

        Uri pageAddress = new(siteAddress + (resolver?.SourceFileOf(page.PhysicalPath).Address ?? "/"));
        TranslationKey key = new(prepared.SourceHash, pageAddress.AbsoluteUri, page.RawQuery, prepared.ReferencesHash);
        return await _queue.DoOnceAsync(key, prepared.Source.Text.Length, () => Translate(prepared, new FullAddresses(pageAddress, page.RawQuery)));
    }

    /// <summary>What the text is made of for the reader, or null if finding that takes too long.</summary>
    /// <param name="around">The values that the text is one of, or null for a text of its own.</param>
    private async Task<PreparedText?> PrepareAsync(string markdown, MarkdownPage page, ValuesAround? around = null)
    {
        around ??= new ValuesAround();
        MarkdownSource source = new(markdown, resolver?.PageFileOf(page.PhysicalPath) ?? new SourceFile("", null));
        IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null;
        IReadOnlySet<WrittenReference> withoutSection = new HashSet<WrittenReference>();
        IReadOnlySet<string> linksWithCard = new HashSet<string>();
        if (resolver is not null)
        {
            ReferencesFound found = await FindReferencesAsync(source);
            IReadOnlyDictionary<string, FileParts> parts = PartsOf(source, found, page);
            if (MayPutFilesIn(found, source, page))
            {
                if (await inplace!.PutInAsync(source, page, FindReferencesAndSectionsAsync) is not { } stitched)
                    return null;
                (source, withoutSection, parts) = (stitched.Source, stitched.WithoutSection, stitched.Parts);
                found = await FindReferencesAsync(source);
            }
            if (found.TookTooLong)
                return null;
            // (The entries of an earlier state have no cards)
            if (found.Linked.Count > 0 && !page.IsEarlierState)
                linksWithCard = resolver.WithCard([.. found.Linked.Take(MostPaths)], page.Reader);
            if (found.References.Count > 0)
            {
                Dictionary<WrittenReference, ReferenceTarget?> targets = await TargetsOfAsync(found, source, withoutSection, parts, page, around);
                // The fields of lists show a reference by the title of the entry
                foreach (FoundReference reference in found.References.Where(reference => reference.Field?.IsWhole == true))
                {
                    SourceFile file = source.PartAt(reference.TextPosition).File;
                    WrittenReference written = reference.Reference.In(file);
                    if (ItemReferences.IfReference(items?.FieldOf(file.Directory, reference.Field, page), reference.Field) is not null
                        && targets.GetValueOrDefault(written) is { EntryTitle: null } target)
                    {
                        target = resolver.WithTitle(target, page.Reader, out WrittenValue? title);
                        targets[written] = title is null ? target
                            : target with { EntryTitle = await ShownAsync(new ReferenceValue(target.EntryTitle, title), page, around) ?? target.EntryTitle };
                    }
                }
                references = targets;
            }
        }
        return new PreparedText(source, references) { LinksWithCard = linksWithCard };
    }

    /// <summary>What the file of the page has in it that it may mention itself.</summary>
    private static Dictionary<string, FileParts> PartsOf(MarkdownSource source, ReferencesFound found, MarkdownPage page)
        => new(StringComparer.OrdinalIgnoreCase)
        {
            [source.Parts[0].File.Path ?? ""] = page.Fields is { } fields ? FileParts.OfFields(fields) : FileParts.Of(source.Text, found)
        };

    private bool MayPutFilesIn(ReferencesFound found, MarkdownSource source, MarkdownPage page)
        => inplace is not null && !page.IsEarlierState && !found.TookTooLong
            && found.References.Any(reference => inplace.MayBePutIn(reference, source.Parts[0].File.Directory, page));

    /// <summary>Where the references lead for the reader. One that isn't among them is ordinary text.</summary>
    /// <param name="withoutSection">Those to a section that the file they lead to doesn't have.</param>
    private async Task<Dictionary<WrittenReference, ReferenceTarget?>> TargetsOfAsync(ReferencesFound found, MarkdownSource source,
        IReadOnlySet<WrittenReference> withoutSection, IReadOnlyDictionary<string, FileParts> parts, MarkdownPage page, ValuesAround around)
    {
        Dictionary<WrittenReference, ReferenceTarget?> targets = resolver!.Resolve([.. found.References.Select(reference => (reference.Reference, reference.TextPosition))
            .Select(written => written.Reference.In(source.PartAt(written.TextPosition).File))
            .Distinct().Where(written => !FileParts.AreMissing(written, parts)).Take(MostPaths)], page, parts)
            .ToDictionary(target => target.Key, target => withoutSection.Contains(target.Key) && target.Value is not null
                ? target.Value with { LacksSection = true } : target.Value);
        foreach ((WrittenReference written, ReferenceTarget? target) in targets.ToList())
            if (target is { WrittenValue: { } value })
                targets[written] = target with { Value = await ShownAsync(new ReferenceValue(target.Value, value), page, around), WrittenValue = null };
        return targets;
    }

    /// <summary>
    /// The references that are written in the text itself, in order, with where each leads for the reader (null for nowhere): for the editors,
    /// which color them. None in a text that isn't rendered, as it is too large or takes too long. Asked as <see cref="RenderAsync"/> is.
    /// </summary>
    public async Task<IReadOnlyList<(FoundReference Reference, ReferenceTarget? Target)>> ReferencesInAsync(string markdown, MarkdownPage page)
    {
        if (resolver is null || Encoding.UTF8.GetByteCount(markdown) > limits.MaxRenderedMarkdownBytes)
            return [];
        SourceFile file = resolver.PageFileOf(page.PhysicalPath);
        MarkdownSource source = new(markdown, file);
        ReferencesFound found = await FindReferencesAsync(source);
        if (found.TookTooLong || found.References.Count == 0)
            return [];
        // (Only put in to find the sections that aren't there)
        StitchedText? stitched = MayPutFilesIn(found, source, page) ? await inplace!.PutInAsync(source, page, FindReferencesAndSectionsAsync) : null;
        Dictionary<WrittenReference, ReferenceTarget?> targets = await TargetsOfAsync(found, source, stitched?.WithoutSection ?? new HashSet<WrittenReference>(),
            PartsOf(source, found, page), page, new ValuesAround());
        return [.. found.References.Where(reference => targets.ContainsKey(reference.Reference.In(file)))
            .Select(reference => (reference, targets[reference.Reference.In(file)])).OrderBy(reference => reference.reference.Start)];
    }

    /// <summary>The names of the sections (and fields) of a text, in order. None of one that isn't rendered, as it is too large or takes too long.</summary>
    /// <param name="file">The file it is of.</param>
    public async Task<IReadOnlyList<string>> SectionsInAsync(string markdown, SourceFile file)
        => Encoding.UTF8.GetByteCount(markdown) > limits.MaxRenderedMarkdownBytes ? []
            : [.. (await FindReferencesAndSectionsAsync(new MarkdownSource(markdown, file))).Sections
                .Where(section => section.Value.Count > 0).OrderBy(section => section.Value[0].Start).Select(section => section.Key)];

    /// <summary>The same for two that have the same in them.</summary>
    private static string HashOf<T>(T value)
        => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, HashedJson)));

    private static readonly JsonSerializerOptions HashedJson = new() { IncludeFields = true }; // (tuples have fields)

    /// <summary>False only if it has none. Quick, so that most texts needn't be parsed to find out.</summary>
    private bool MayHaveReferences(MarkdownSource source) => EntryReference.MayPathsBeIn(source.Text) || MarkdownLinks.MayBeIn(source.Text)
        || resolver?.KeywordsIn(source) is not null;

    private Task<ReferencesFound> FindReferencesAsync(MarkdownSource source)
        => MayHaveReferences(source) ? FindReferencesAndSectionsAsync(source)
            : Task.FromResult(ReferencesFound.Nothing(TimeSpan.Zero));

    private Task<ReferencesFound> FindReferencesAndSectionsAsync(MarkdownSource source)
    {
        (KeywordsInText Keywords, string Version)? keywords = resolver?.KeywordsIn(source);
        ReferencesKey key = new(HashOf((source.Text, source.Values)), keywords is null ? "" : HashOf((keywords.Value.Version, source.Parts)));
        return _queue.DoOnceAsync(key, source.Text.Length, () => ReferencesIn(source, keywords?.Keywords));
    }

    private static ReferencesFound ReferencesIn(MarkdownSource source, KeywordsInText? keywords)
    {
        long started = Stopwatch.GetTimestamp();
        try
        {
            (IReadOnlyList<FoundReference> references, IReadOnlyDictionary<string, IReadOnlyList<SectionExtent>> sections, IReadOnlySet<string> linked)
                = MarkdownRenderer.ReferencesIn(source, MostTime, keywords);
            bool mentionsItself = references.Any(found => found.Reference is { IsKeyword: true, Text: ['#', ..] });
            return new ReferencesFound(references, sections, Stopwatch.GetElapsedTime(started))
            {
                Fields = mentionsItself ? FieldValue.AllIn(source.Text) : [], Linked = linked
            };
        }
        catch (RenderingTookTooLongException)
        {
            return ReferencesFound.Nothing(Stopwatch.GetElapsedTime(started), tookTooLong: true);
        }
        catch (Exception)
        {
            return ReferencesFound.Nothing(Stopwatch.GetElapsedTime(started)); // (rendering it fails the same way, and says so)
        }
    }

    /// <param name="markdown">The text of the file itself, which is shown if the whole can't be rendered.</param>
    private RenderedMarkdown Render(string markdown, PreparedText prepared, MarkdownPage page, IReadOnlyDictionary<string, ListDefinition>? lists)
    {
        try
        {
            return MarkdownRenderer.Render(prepared.Source, page.SiteHost, page.RawQuery, MostTime, prepared.References, lists, prepared.LinksWithCard);
        }
        catch (RenderingTookTooLongException)
        {
            return TooSlow(markdown);
        }
        catch (Exception e)
        {
            logger.LogInformation(e, "A markdown file could not be rendered, and is shown as source");
            return AsSource(markdown, "not-renderable", texts.CantBeRendered);
        }
    }

    private MarkdownTranslation Translate(PreparedText prepared, FullAddresses addresses)
    {
        try
        {
            // (More than that isn't shown in the editor either)
            return MarkdownRenderer.Translate(prepared.Source, addresses, MostTime, limits.MaxTextBytes, prepared.References) is { } translated
                ? new MarkdownTranslation(translated, null)
                : MarkdownTranslation.None(texts.TranslationTooLarge(ByteSizes.Format(limits.MaxTextBytes)));
        }
        catch (RenderingTookTooLongException)
        {
            return MarkdownTranslation.None(texts.TooSlowToTranslate);
        }
        catch (Exception e)
        {
            logger.LogInformation(e, "A markdown file could not be translated to CommonMark");
            return MarkdownTranslation.None(texts.CantBeTranslated);
        }
    }

    private RenderedMarkdown TooSlow(string markdown)
    {
        logger.LogInformation("A markdown file of {Characters} characters took too long to render, and is shown as source", markdown.Length);
        return AsSource(markdown, "too-slow", texts.TooSlowToRender);
    }

    /// <summary>Why it isn't rendered (<paramref name="reason"/> for scripts and tests), and the text as it is written.</summary>
    private static RenderedMarkdown AsSource(string markdown, string reason, string why)
    {
        string notice = $"""<div class="alert alert-warning" role="alert" data-shown-as-source="{reason}">{WebUtility.HtmlEncode(why)}</div>""" + "\n";
        string source = $"""<pre class="markdown-source" {SourcePositions.LineAttribute}="1" {SourcePositions.ColumnAttribute}="1">{"\n"}{WebUtility.HtmlEncode(markdown)}</pre>""" + "\n";
        return new RenderedMarkdown(notice + source, HasMath: false, HasDiagrams: false, HasAbbreviations: false) { Blocks = [notice, source] };
    }

    public void Dispose() => _queue.Dispose();
}
