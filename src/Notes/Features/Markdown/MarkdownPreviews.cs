using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Notes.Features.Helpers;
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
public sealed class MarkdownPreviews(LimitsConfig limits, MarkdownTexts texts, ILogger<MarkdownPreviews> logger, ReferenceResolver? resolver = null,
    InplaceFiles? inplace = null) : IDisposable
{
    /// <summary>How long one file may take: far longer than any that isn't made to be slow.</summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromSeconds(5);

    /// <summary>What took at least this long is kept for <see cref="KeptFor"/>, so that loading the page again doesn't render it again.</summary>
    private static readonly TimeSpan KeptIfSlowerThan = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(1);

    /// <summary>The characters of the texts whose renderings are kept, together (their HTML is a few times that).</summary>
    private const long MostKeptCharacters = 16 * 1024 * 1024;

    /// <summary>
    /// How many different paths of one text are looked up. Far more than any file mentions that isn't made to keep the disk busy.
    /// </summary>
    public const int MostPaths = 1000;

    /// <summary>How many are rendered at once, so that slow ones leave processors for everything else. The rest wait.</summary>
    private readonly SemaphoreSlim _rendering = new(Math.Max(1, Environment.ProcessorCount / 2));

    private readonly MemoryCache _recent = new(new MemoryCacheOptions { SizeLimit = MostKeptCharacters });
    private readonly Lock _recentLock = new();

    /// <summary>
    /// What a rendering depends on: the text (by its hash) and the files its parts are from, where it is shown, and where its references lead for the reader. Readers for whom
    /// any of them leads elsewhere never share one.
    /// </summary>
    private sealed record Key(string SourceHash, string SiteHost, string RawQuery, string References);

    /// <summary>For <see cref="ReferencesIn"/>, which depends on the text alone.</summary>
    private sealed record ReferencesKey(string TextHash);

    /// <summary>
    /// <see cref="MarkdownRenderer.Render"/>, or the source of the text where it can't be rendered. Asked in the request of the reader (or with
    /// their unlocks, see <see cref="Passwords.PasswordLocks.WithUnlocks"/>), as where the references lead depends on it.
    /// </summary>
    public async Task<RenderedMarkdown> RenderAsync(string markdown, MarkdownPage page)
    {
        if (Encoding.UTF8.GetByteCount(markdown) > limits.MaxRenderedMarkdownBytes)
            return AsSource(markdown, "too-large", texts.TooLargeToRender(ByteSizes.Format(limits.MaxRenderedMarkdownBytes)));

        MarkdownSource source = new(markdown, resolver?.DirectoryOf(page.PhysicalPath) ?? "");
        IReadOnlyDictionary<WrittenPath, ReferenceTarget?>? references = null;
        if (resolver is not null)
        {
            ReferencesFound found = await FindReferencesAsync(markdown);
            if (inplace is not null && !page.IsEarlierState && !found.TookTooLong
                && found.References.Any(reference => reference.Reference.Type == ReferenceType.Inplace && reference.CanBeReplaced))
            {
                if (await inplace.PutInAsync(source, page, FindReferencesAsync) is not { } withFiles)
                    return TooSlow(markdown);
                source = withFiles;
                found = await FindReferencesAsync(source.Text);
            }
            if (found.TookTooLong)
                return TooSlow(markdown);
            if (found.References.Count > 0)
                references = resolver.Resolve([.. found.References
                    .Select(reference => new WrittenPath(source.PartAt(reference.PathPosition).File.Directory, reference.Reference.Path))
                    .Distinct().Take(MostPaths)], page);
        }

        Key key = new(HashOf((source.Text, source.Parts)), page.SiteHost.ToLowerInvariant(), page.RawQuery, references is null ? "" : HashOf(references.ToList()));
        return await DoOnceAsync(key, source.Text.Length, () => Render(markdown, source, page, references));
    }

    /// <summary>The same for two that have the same in them.</summary>
    private static string HashOf<T>(T value)
        => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, HashedJson)));

    private static readonly JsonSerializerOptions HashedJson = new() { IncludeFields = true }; // (tuples have fields)

    private Task<ReferencesFound> FindReferencesAsync(string text)
        => PathReference.MayBeIn(text) ? DoOnceAsync(new ReferencesKey(HashOf(text)), text.Length, () => ReferencesIn(text))
            : Task.FromResult(new ReferencesFound([], TimeSpan.Zero));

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

    private static ReferencesFound ReferencesIn(string markdown)
    {
        long started = Stopwatch.GetTimestamp();
        try
        {
            IReadOnlyList<FoundReference> found = MarkdownRenderer.ReferencesIn(markdown, MostTime);
            return new ReferencesFound(found, Stopwatch.GetElapsedTime(started));
        }
        catch (RenderingTookTooLongException)
        {
            return new ReferencesFound([], Stopwatch.GetElapsedTime(started), TookTooLong: true);
        }
        catch (Exception)
        {
            return new ReferencesFound([], Stopwatch.GetElapsedTime(started)); // (rendering it fails the same way, and says so)
        }
    }

    /// <param name="markdown">The text of the file itself, which is shown if the whole can't be rendered.</param>
    private RenderedMarkdown Render(string markdown, MarkdownSource source, MarkdownPage page,
        IReadOnlyDictionary<WrittenPath, ReferenceTarget?>? references)
    {
        try
        {
            return MarkdownRenderer.Render(source, page.SiteHost, page.RawQuery, MostTime, references);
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
