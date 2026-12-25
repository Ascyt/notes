using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Notes.Features.Helpers;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.CommonMark;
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
public sealed class MarkdownPreviews(LimitsConfig limits, MarkdownTexts texts, ILogger<MarkdownPreviews> logger, ReferenceResolver? resolver = null,
    InplaceFiles? inplace = null, ItemsInText? items = null) : IDisposable
{
    /// <summary>How long one file may take: far longer than any that isn't made to be slow.</summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromSeconds(5);

    /// <summary>What took at least this long is kept for <see cref="KeptFor"/>, so that loading the page again doesn't render it again.</summary>
    private static readonly TimeSpan KeptIfSlowerThan = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(1);

    /// <summary>The characters of the texts whose renderings are kept, together (their HTML is a few times that).</summary>
    private const long MostKeptCharacters = 16 * 1024 * 1024;

    /// <summary>
    /// How many different paths and keywords of one text are looked up. Far more than any file mentions that isn't made to keep the disk busy.
    /// </summary>
    public const int MostPaths = 1000;

    /// <summary>How many are rendered at once, so that slow ones leave processors for everything else. The rest wait.</summary>
    private readonly SemaphoreSlim _rendering = new(Math.Max(1, Environment.ProcessorCount / 2));

    private readonly MemoryCache _recent = new(new MemoryCacheOptions { SizeLimit = MostKeptCharacters });
    private readonly Lock _recentLock = new();

    /// <summary>
    /// What a rendering depends on: the text (by its hash) and the files its parts are from, where it is shown, where its references lead for
    /// the reader, and the lists the files are items of. Readers for whom any of them leads elsewhere never share one.
    /// </summary>
    private sealed record Key(string SourceHash, string SiteHost, string RawQuery, string References, string Lists);

    /// <summary>The same for a translation, in which the addresses are full ones.</summary>
    private sealed record TranslationKey(string SourceHash, string PageAddress, string RawQuery, string References);

    /// <summary>A text with the files put in place in it, and where its references lead for the reader (null if it has none).</summary>
    private sealed record PreparedText(MarkdownSource Source, IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? References)
    {
        public string SourceHash => HashOf((Source.Text, Source.Parts, Source.Values));
        public string ReferencesHash => References is null ? "" : HashOf(References.ToList());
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
            lists is { Count: > 0 } ? HashOf(lists) : "");
        return await DoOnceAsync(key, prepared.Source.Text.Length, () => Render(markdown, prepared.Source, page, prepared.References, lists));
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
        return await DoOnceAsync(key, prepared.Source.Text.Length, () => Translate(prepared, new FullAddresses(pageAddress, page.RawQuery)));
    }

    /// <summary>What the text is made of for the reader, or null if finding that takes too long.</summary>
    private async Task<PreparedText?> PrepareAsync(string markdown, MarkdownPage page)
    {
        MarkdownSource source = new(markdown, resolver?.DirectoryOf(page.PhysicalPath) ?? "");
        IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references = null;
        IReadOnlySet<WrittenReference> withoutSection = new HashSet<WrittenReference>();
        if (resolver is not null)
        {
            ReferencesFound found = await FindReferencesAsync(source);
            if (inplace is not null && page is { PutsFilesInPlace: true, IsEarlierState: false } && !found.TookTooLong
                && found.References.Any(reference => inplace.MayBePutIn(reference, source.Parts[0].File.Directory, page)))
            {
                if (await inplace.PutInAsync(source, page, FindReferencesAndSectionsAsync) is not { } stitched)
                    return null;
                (source, withoutSection) = (stitched.Source, stitched.WithoutSection);
                found = await FindReferencesAsync(source);
            }
            if (found.TookTooLong)
                return null;
            if (found.References.Count > 0)
            {
                Dictionary<WrittenReference, ReferenceTarget?> targets = resolver.Resolve([.. found.References
                    .Select(reference => reference.Reference.In(source.PartAt(reference.TextPosition).File.Directory))
                    .Distinct().Take(MostPaths)], page)
                    .ToDictionary(found => found.Key, found => withoutSection.Contains(found.Key) && found.Value is not null
                        ? found.Value with { LacksSection = true } : found.Value);
                // The fields of lists show a reference by the title of the entry
                foreach (FoundReference reference in found.References.Where(reference => reference.Field?.IsWhole == true))
                {
                    string directory = source.PartAt(reference.TextPosition).File.Directory;
                    WrittenReference written = reference.Reference.In(directory);
                    if (items?.FieldOf(directory, reference.Field, page)?.Type.Display == ValueDisplay.Reference
                        && targets.GetValueOrDefault(written) is { EntryTitle: null } target)
                        targets[written] = resolver.WithTitle(target, page.Reader);
                }
                references = targets;
            }
        }
        return new PreparedText(source, references);
    }

    /// <summary>The same for two that have the same in them.</summary>
    private static string HashOf<T>(T value)
        => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, HashedJson)));

    private static readonly JsonSerializerOptions HashedJson = new() { IncludeFields = true }; // (tuples have fields)

    private Task<ReferencesFound> FindReferencesAsync(MarkdownSource source)
        => EntryReference.MayPathsBeIn(source.Text) || resolver?.KeywordsIn(source) is not null ? FindReferencesAndSectionsAsync(source)
            : Task.FromResult(ReferencesFound.Nothing(TimeSpan.Zero));

    private Task<ReferencesFound> FindReferencesAndSectionsAsync(MarkdownSource source)
    {
        (KeywordsInText Keywords, string Version)? keywords = resolver?.KeywordsIn(source);
        ReferencesKey key = new(HashOf((source.Text, source.Values)), keywords is null ? "" : HashOf((keywords.Value.Version, source.Parts)));
        return DoOnceAsync(key, source.Text.Length, () => ReferencesIn(source, keywords?.Keywords));
    }

    /// <summary>
    /// What the work makes of a text, done off the request and only so many at once. Who asks for the same while it is being done waits for
    /// that, and what took long is kept for a while.
    /// </summary>
    private Task<T> DoOnceAsync<T>(object key, int characters, Func<T> work)
    {
        lock (_recentLock)
        {
            if (_recent.TryGetValue(key, out Task<T>? known))
                return known!;
            Task<T> doing = Task.Run(() => DoInTurnAsync(key, work));
            return _recent.Set(key, doing, new MemoryCacheEntryOptions { Size = characters + 1, AbsoluteExpirationRelativeToNow = KeptFor });
        }
    }

    private async Task<T> DoInTurnAsync<T>(object key, Func<T> work)
    {
        await _rendering.WaitAsync();
        long started = Stopwatch.GetTimestamp();
        try
        {
            return work();
        }
        finally
        {
            _ = _rendering.Release();
            if (Stopwatch.GetElapsedTime(started) < KeptIfSlowerThan)
                lock (_recentLock)
                    _recent.Remove(key);
        }
    }

    private static ReferencesFound ReferencesIn(MarkdownSource source, KeywordsInText? keywords)
    {
        long started = Stopwatch.GetTimestamp();
        try
        {
            (IReadOnlyList<FoundReference> references, IReadOnlyDictionary<string, IReadOnlyList<SectionExtent>> sections)
                = MarkdownRenderer.ReferencesIn(source, MostTime, keywords);
            return new ReferencesFound(references, sections, Stopwatch.GetElapsedTime(started));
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
    private RenderedMarkdown Render(string markdown, MarkdownSource source, MarkdownPage page,
        IReadOnlyDictionary<WrittenReference, ReferenceTarget?>? references, IReadOnlyDictionary<string, ListDefinition>? lists)
    {
        try
        {
            return MarkdownRenderer.Render(source, page.SiteHost, page.RawQuery, MostTime, references, lists);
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

    public void Dispose()
    {
        _recent.Dispose();
        _rendering.Dispose();
    }
}
