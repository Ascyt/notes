using System.Collections.Concurrent;
using Notes.Features.Auth;
using Notes.Features.Editor;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Markdown.Titles;
using Notes.Features.Passwords;

namespace Notes.Features.Markdown.Preview.Live;

/// <summary>
/// Keeps the previews of markdown files up to date while they are open (docs/development/live-connection.md, "The live preview"): a page
/// that shows one asks to watch it (<see cref="WatchAsync"/>), and is sent the blocks that changed (<see cref="MessageName"/>,
/// <see cref="PreviewChange"/>) whenever the file is edited live (at most every <see cref="UpdateEvery"/>) or saved.
/// </summary>
/// <remarks>
/// Each page is sent what changed since what it was sent last, which is kept for it. Who may no longer read the file is sent nothing more.
/// </remarks>
public sealed class LivePreviews(LiveConnections connections, LiveDocuments documents, MarkdownPreviews previews, FileContentsWriter writer, IPathService paths,
    AccessTree tree, PasswordLocks locks, Config config, TimeProvider time, ILogger<LivePreviews> logger)
    : IHostedService
{
    /// <summary>What changed in the preview: <c>{ from, remove, insert, shift, version }</c> (see <see cref="PreviewChange"/>).</summary>
    public const string MessageName = "previewChange";

    /// <summary>How often a file edited live is rendered again, at most (by the app's clock). A save is rendered at once if it can be.</summary>
    public static readonly TimeSpan UpdateEvery = TimeSpan.FromMilliseconds(500);

    // A page that watches a preview: what it was sent last (its gate keeps the sends to it in order)
    private sealed class Watcher(LiveConnection connection, string physicalPath, string siteHost)
    {
        public LiveConnection Connection { get; } = connection;
        public string PhysicalPath { get; } = physicalPath;
        public string SiteHost { get; } = siteHost;
        public IReadOnlyList<string> Blocks { get; set; } = [];
        public SemaphoreSlim Gate { get; } = new(1, 1);
    }

    // When a file was last rendered, and the rendering that waits for UpdateEvery to pass
    private sealed class Pacing
    {
        public DateTimeOffset LastRendered { get; set; } = DateTimeOffset.MinValue;
        public ITimer? Waiting { get; set; }
    }

    private readonly ConcurrentDictionary<string, Watcher> _watchers = new();
    private readonly Dictionary<string, Pacing> _pacing = new(StringComparer.Ordinal);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        documents.TextChanged += Changed;
        writer.Written += Changed;
        connections.Disconnected += Left;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        documents.TextChanged -= Changed;
        writer.Written -= Changed;
        connections.Disconnected -= Left;
        lock (_pacing)
        {
            foreach (Pacing pacing in _pacing.Values)
                pacing.Waiting?.Dispose();
            _pacing.Clear();
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// The page of the connection shows the preview of the file it has open, made of the text of <paramref name="version"/>
    /// (<see cref="FileVersions.Of"/>), and is kept up to date from now on. Answers <c>{ ok }</c>, and if the text is another by now (the page
    /// was loaded before a change, or its connection was lost meanwhile) also <c>{ blocks, version }</c>, all of the preview as it is now.
    /// </summary>
    public async Task<object> WatchAsync(LiveConnection connection, string siteHost, uint version)
    {
        if (connection.EntryPath is not { } entry || paths.ToPhysicalPath(entry) is not { } physicalPath
            || !MarkdownTitles.IsMarkdown(physicalPath) || !MayRead(connection, physicalPath))
            return new { ok = false };

        Watcher watcher = new(connection, physicalPath, siteHost);
        await watcher.Gate.WaitAsync();
        try
        {
            _watchers[connection.Id] = watcher;
            if (await TextOfAsync(physicalPath) is not { } text)
                return new { ok = false };
            watcher.Blocks = (await previews.RenderAsync(text, siteHost)).Blocks;
            uint current = FileVersions.Of(text);
            return current == version ? new { ok = true } : new { ok = true, blocks = watcher.Blocks, version = current };
        }
        finally
        {
            _ = watcher.Gate.Release();
        }
    }

    /// <summary>The page no longer shows a preview (or closed).</summary>
    public void Unwatch(string connectionId) => _watchers.TryRemove(connectionId, out _);

    private void Left(LiveConnection connection) => Unwatch(connection.Id);

    private bool MayRead(LiveConnection connection, string physicalPath)
    {
        using (locks.WithUnlocks(connection.Unlocks))
            return tree.CanOpen(connection.User, physicalPath);
    }

    /// <summary>The text as the page of the file reads it: as it is edited live, otherwise on disk. Null if it is gone or no text.</summary>
    private async Task<string?> TextOfAsync(string physicalPath)
    {
        if (await documents.TextOfAsync(physicalPath) is { } live)
            return live;
        try
        {
            return File.Exists(physicalPath) ? await FileVersions.ReadTextAsync(physicalPath, config.Limits.MaxTextBytes) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ---- Changes

    /// <summary>
    /// The file changed: rendered at once if it wasn't for <see cref="UpdateEvery"/>, otherwise once that has passed (what changes meanwhile
    /// comes along). May be called under the gate of a document edited live: the rendering waits for nothing here.
    /// </summary>
    private void Changed(string physicalPath)
    {
        if (!_watchers.Values.Any(watcher => watcher.PhysicalPath == physicalPath))
            return;
        lock (_pacing)
        {
            if (!_pacing.TryGetValue(physicalPath, out Pacing? pacing))
                _pacing[physicalPath] = pacing = new Pacing();
            if (pacing.Waiting is not null)
                return;
            DateTimeOffset now = time.GetUtcNow();
            TimeSpan wait = pacing.LastRendered + UpdateEvery - now;
            if (wait <= TimeSpan.Zero)
            {
                pacing.LastRendered = now;
                _ = Task.Run(() => SendChangesAsync(physicalPath));
            }
            else
                pacing.Waiting = time.CreateTimer(_ => Waited(physicalPath), null, wait, Timeout.InfiniteTimeSpan);
        }
    }

    private void Waited(string physicalPath)
    {
        lock (_pacing)
        {
            if (!_pacing.TryGetValue(physicalPath, out Pacing? pacing))
                return;
            pacing.Waiting?.Dispose();
            pacing.Waiting = null;
            pacing.LastRendered = time.GetUtcNow();
        }
        _ = SendChangesAsync(physicalPath);
    }

    /// <summary>Renders the file and sends each page that watches it what changed for it.</summary>
    private async Task SendChangesAsync(string physicalPath)
    {
        try
        {
            List<Watcher> watching = [.. _watchers.Values.Where(watcher => watcher.PhysicalPath == physicalPath)];
            if (watching.Count == 0)
            {
                Forget(physicalPath);
                return;
            }
            if (await TextOfAsync(physicalPath) is not { } text)
                return;
            uint version = FileVersions.Of(text);
            // (Links to the page's own host stay in the tab: rendered for each host the pages were opened at, which is mostly one)
            foreach (IGrouping<string, Watcher> byHost in watching.GroupBy(watcher => watcher.SiteHost, StringComparer.OrdinalIgnoreCase))
            {
                IReadOnlyList<string> blocks = (await previews.RenderAsync(text, byHost.Key)).Blocks;
                foreach (Watcher watcher in byHost)
                    await SendAsync(watcher, blocks, version);
            }
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not update the live preview of a file");
        }
    }

    private async Task SendAsync(Watcher watcher, IReadOnlyList<string> blocks, uint version)
    {
        await watcher.Gate.WaitAsync();
        try
        {
            // (Gone meanwhile, or watching anew: what the page has is another rendering)
            if (!_watchers.TryGetValue(watcher.Connection.Id, out Watcher? current) || current != watcher
                || !MayRead(watcher.Connection, watcher.PhysicalPath))
                return;
            if (PreviewChange.Between(watcher.Blocks, blocks) is not { } change)
                return;
            watcher.Blocks = blocks;
            await connections.SendAsync(watcher.Connection, MessageName,
                new { from = change.From, remove = change.Remove, insert = change.Insert, shift = change.Shift, version });
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not send a page a change of its preview");
        }
        finally
        {
            _ = watcher.Gate.Release();
        }
    }

    // Nobody watches the file any more: its pacing is of no more use
    private void Forget(string physicalPath)
    {
        lock (_pacing)
        {
            if (_pacing.TryGetValue(physicalPath, out Pacing? pacing) && pacing.Waiting is null)
                _ = _pacing.Remove(physicalPath);
        }
    }
}
