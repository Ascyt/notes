using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace Notes.Features.Markdown.Rendering;

/// <summary>
/// Does what takes a text apart off the requests, only so many at once, and keeps what took long for a while, so that asking again doesn't do it
/// again.
/// </summary>
internal sealed class RenderingQueue : IDisposable
{
    /// <summary>What took at least this long is kept for <see cref="KeptFor"/>.</summary>
    private static readonly TimeSpan KeptIfSlowerThan = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(1);

    /// <summary>The characters of the texts of which something is kept, together (their HTML is a few times that).</summary>
    private const long MostKeptCharacters = 16 * 1024 * 1024;

    /// <summary>How many are worked on at once, so that slow ones leave processors for everything else. The rest wait.</summary>
    private readonly SemaphoreSlim _working = new(Math.Max(1, Environment.ProcessorCount / 2));

    private readonly MemoryCache _recent = new(new MemoryCacheOptions { SizeLimit = MostKeptCharacters });
    private readonly Lock _recentLock = new();

    /// <summary>What the work makes of a text. Who asks for the same while it is being done waits for that.</summary>
    /// <param name="key">All that the result depends on.</param>
    /// <param name="characters">How long the text is.</param>
    public Task<T> DoOnceAsync<T>(object key, int characters, Func<T> work)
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
        await _working.WaitAsync();
        long started = Stopwatch.GetTimestamp();
        try
        {
            return work();
        }
        finally
        {
            _ = _working.Release();
            if (Stopwatch.GetElapsedTime(started) < KeptIfSlowerThan)
                lock (_recentLock)
                    _recent.Remove(key);
        }
    }

    public void Dispose()
    {
        _recent.Dispose();
        _working.Dispose();
    }
}
