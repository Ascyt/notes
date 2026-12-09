using System.Collections.Concurrent;
using System.Text.Json;
using Notes.Features.Passwords;

namespace Notes.Features.Live;

/// <summary>
/// Tells each page one message (<see cref="Message"/>) whenever what it holds changed for that page (docs/development/live-connection.md):
/// when the page connects, at once when something wakes it (<see cref="ListenToChanges"/>), and every <see cref="ProgressEvery"/> while
/// something moves on by itself (<see cref="IsMoving"/>: how far work got). What a page is told is computed for its user, with what its
/// browser has unlocked, and only sent when it isn't what that page was sent last.
/// </summary>
public abstract class LiveUpdates(LiveConnections connections, PasswordLocks locks, TimeProvider time, ILogger logger) : BackgroundService
{
    /// <summary>How often a page is told how far work got, at most (by the app's clock, so that tests move it).</summary>
    public static readonly TimeSpan ProgressEvery = TimeSpan.FromSeconds(1);

    /// <summary>The app's clock.</summary>
    protected TimeProvider Time { get; } = time;

    /// <summary>The connections that are open, for a message about them.</summary>
    protected LiveConnections Connections => connections;

    /// <summary>The password locks, for what is asked with the unlocks of another connection than the one told.</summary>
    protected PasswordLocks Locks => locks;

    /// <summary>The name the page's scripts listen to (<c>live.on</c>).</summary>
    protected abstract string Message { get; }

    /// <summary>What the page of the connection is told now. Runs with the unlocks of its browser.</summary>
    protected abstract object DataFor(LiveConnection connection);

    /// <summary>Whether something moves on by itself now, so that pages are told again every <see cref="ProgressEvery"/>.</summary>
    protected abstract bool IsMoving { get; }

    /// <summary>Starts calling <paramref name="wake"/> on every change (until disposed). Connecting pages wake it anyway.</summary>
    protected abstract IDisposable ListenToChanges(Action wake);

    /// <summary>Before each round of telling the pages (with the connections that are open), for what has to know which ones are.</summary>
    protected virtual void BeforeTelling(IReadOnlyCollection<LiveConnection> open)
    {
    }

    // What each connection was sent last, so that it is only sent what changed
    private readonly ConcurrentDictionary<string, string> _sent = new();
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using IDisposable listening = ListenToChanges(Wake);
        connections.Connected += WakeFor;
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                // A change while the pages are told wakes the next round at once
                TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref _changed, changed);
                await TellWhatChangedAsync(stopping);

                // Until something changes; while something moves, also until it is time to tell how far it got
                using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                TimeSpan wait = IsMovingSafely() ? ProgressEvery : Timeout.InfiniteTimeSpan;
                _ = await Task.WhenAny(changed.Task, Task.Delay(wait, Time, waiting.Token));
                await waiting.CancelAsync();
            }
        }
        finally
        {
            connections.Connected -= WakeFor;
        }
    }

    /// <summary>Tells the pages again soon (what changed only).</summary>
    protected void Wake() => Volatile.Read(ref _changed).TrySetResult();

    private void WakeFor(LiveConnection connection) => Wake();

    private bool IsMovingSafely()
    {
        try
        {
            return IsMoving;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell whether the live message {message} changes by itself", Message);
            return false;
        }
    }

    private async Task TellWhatChangedAsync(CancellationToken stopping)
    {
        IReadOnlyCollection<LiveConnection> open = connections.Open;
        try
        {
            BeforeTelling(open);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not prepare the live message {message}", Message);
        }

        foreach (LiveConnection connection in open)
        {
            try
            {
                JsonElement data;
                using (locks.WithUnlocks(connection.Unlocks))
                    data = JsonSerializer.SerializeToElement(DataFor(connection), JsonSerializerOptions.Web);
                string text = data.GetRawText();
                if (_sent.TryGetValue(connection.Id, out string? last) && last == text)
                    continue;
                _sent[connection.Id] = text;
                await connections.SendAsync(connection, Message, data, stopping);
            }
            catch (Exception e) when (e is not OperationCanceledException || !stopping.IsCancellationRequested)
            {
                logger.LogWarning(e, "Could not tell a page the live message {message}", Message);
            }
        }

        // (What was sent to those that closed meanwhile is of no more use)
        foreach (string id in _sent.Keys.Except(open.Select(connection => connection.Id)))
            _ = _sent.TryRemove(id, out _);
    }

    /// <summary>A listening that <paramref name="unsubscribe"/> ends, for <see cref="ListenToChanges"/>.</summary>
    protected static IDisposable Listening(Action subscribe, Action unsubscribe)
    {
        subscribe();
        return new Unsubscribing(unsubscribe);
    }

    /// <summary>Several listenings as one.</summary>
    protected static IDisposable All(params IDisposable[] listenings) => new Unsubscribing(() =>
    {
        foreach (IDisposable listening in listenings)
            listening.Dispose();
    });

    private sealed class Unsubscribing(Action unsubscribe) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
                unsubscribe();
        }
    }
}
