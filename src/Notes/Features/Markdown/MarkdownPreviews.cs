using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Preview;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown;

/// <summary>
/// Renders the markdown files for their readers (<see cref="MarkdownRenderer"/>) within limits, as a file is written by someone else than who
/// waits for it: how large it is, how long it takes, and how many are rendered at once. What can't be rendered is shown as its source, below
/// why, so that it stays readable and can be repaired in the editor.
/// </summary>
public sealed class MarkdownPreviews(LimitsConfig limits, MarkdownTexts texts, ILogger<MarkdownPreviews> logger) : IDisposable
{
    /// <summary>How long one file may take: far longer than any that isn't made to be slow.</summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromSeconds(5);

    /// <summary>What took at least this long is kept for <see cref="KeptFor"/>, so that loading the page again doesn't render it again.</summary>
    private static readonly TimeSpan KeptIfSlowerThan = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(1);

    /// <summary>The characters of the texts whose renderings are kept, together (their HTML is a few times that).</summary>
    private const long MostKeptCharacters = 16 * 1024 * 1024;

    /// <summary>How many are rendered at once, so that slow ones leave processors for everything else. The rest wait.</summary>
    private readonly SemaphoreSlim _rendering = new(Math.Max(1, Environment.ProcessorCount / 2));

    private readonly MemoryCache _recent = new(new MemoryCacheOptions { SizeLimit = MostKeptCharacters });
    private readonly Lock _recentLock = new();

    /// <summary>What a rendering depends on: the text (by its hash), and where it is shown.</summary>
    private sealed record Key(string TextHash, string SiteHost, string RawQuery);

    /// <summary><see cref="MarkdownRenderer.Render"/>, or the source of the text where it can't be rendered.</summary>
    public Task<RenderedMarkdown> RenderAsync(string markdown, string siteHost, string rawQuery = "raw")
    {
        if (Encoding.UTF8.GetByteCount(markdown) > limits.MaxRenderedMarkdownBytes)
            return Task.FromResult(AsSource(markdown, "too-large", texts.TooLargeToRender(ByteSizes.Format(limits.MaxRenderedMarkdownBytes))));

        Key key = new(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(markdown))), siteHost.ToLowerInvariant(), rawQuery);
        lock (_recentLock)
        {
            // (One that is still being rendered is waited for, rather than rendered once for each who asks)
            if (_recent.TryGetValue(key, out Task<RenderedMarkdown>? known))
                return known!;
            Task<RenderedMarkdown> rendering = Task.Run(() => RenderInTurnAsync(key, markdown, siteHost, rawQuery));
            return _recent.Set(key, rendering, new MemoryCacheEntryOptions { Size = markdown.Length + 1, AbsoluteExpirationRelativeToNow = KeptFor });
        }
    }

    private async Task<RenderedMarkdown> RenderInTurnAsync(Key key, string markdown, string siteHost, string rawQuery)
    {
        await _rendering.WaitAsync();
        long started = Stopwatch.GetTimestamp();
        try
        {
            return MarkdownRenderer.Render(markdown, siteHost, rawQuery, MostTime);
        }
        catch (RenderingTookTooLongException)
        {
            logger.LogInformation("A markdown file of {Characters} characters took too long to render, and is shown as source", markdown.Length);
            return AsSource(markdown, "too-slow", texts.TooSlowToRender);
        }
        catch (Exception e)
        {
            logger.LogInformation(e, "A markdown file could not be rendered, and is shown as source");
            return AsSource(markdown, "not-renderable", texts.CantBeRendered);
        }
        finally
        {
            _ = _rendering.Release();
            if (Stopwatch.GetElapsedTime(started) < KeptIfSlowerThan)
                lock (_recentLock)
                    _recent.Remove(key);
        }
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
