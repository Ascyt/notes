using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace Notes.Features.Operations;

/// <summary>
/// Work that a request starts and that may go on after it was answered (docs/development/storage-operations.md, Going on without the page): the
/// request is answered once the work is done, or a while after it is under way, if that comes first. The app waits for what goes on when it stops.
/// </summary>
public sealed class OngoingWork(StorageOperations operations, ILogger<OngoingWork> logger) : IHostedService
{
    /// <summary>How often it is looked whether the request can be answered.</summary>
    private static readonly TimeSpan LooksEvery = TimeSpan.FromMilliseconds(50);

    private readonly ConcurrentDictionary<Task, byte> _goingOn = new();

    /// <summary>How long a request waits for its work once that is under way. Real time: this is how long a person waits.</summary>
    public TimeSpan AnswersAfter { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Whether the request wants to be answered before its work is done (<c>Prefer: respond-async</c>).</summary>
    public static bool MayAnswerEarly(HttpRequest request)
        => request.Headers["Prefer"].Any(value => value?.Split(',').Any(part => part.Trim().Equals("respond-async",
            StringComparison.OrdinalIgnoreCase)) == true);

    /// <summary>
    /// Does the work and answers with its result, or before that with what the work said (<see cref="Work.MayBeAnswered"/>). It is done as the
    /// user of the request, also once that is over; what else it needs of the request (its unlocked passwords) it has to bring along.
    /// </summary>
    public async Task<IActionResult> RunAsync(HttpRequest request, ClaimsPrincipal user, Func<Work, Task<IActionResult>> run)
    {
        Work work = new(operations);
        if (!MayAnswerEarly(request))
            return await run(work);

        Task<IActionResult> running = Task.Run(async () =>
        {
            using IDisposable asked = operations.AskedForBy(user, () => work.IsAnswered);
            return await run(work);
        });
        // (Before the request can be answered: the app must not stop in between without waiting for it)
        _goingOn[running] = 0;
        _ = running.ContinueWith(ended =>
        {
            _ = _goingOn.TryRemove(running, out _);
            // (A request that waited for it is answered with the error)
            if (work.IsAnswered && ended.Exception is { } error)
                logger.LogError(error, "Work that went on after its request was answered failed");
        }, TaskScheduler.Default);

        Stopwatch? underWay = null;
        while (await Task.WhenAny(running, Task.Delay(LooksEvery)) != running)
        {
            if (!work.IsUnderWay)
            {
                underWay = null;
                continue;
            }
            underWay ??= Stopwatch.StartNew();
            if (underWay.Elapsed >= AnswersAfter && work.TryAnswer() is { } answer)
                return answer;
        }
        return await running;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>What can be cancelled was told to stop with the app; the rest is waited for, as long as the host allows it.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(_goingOn.Keys).WaitAsync(cancellationToken);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Work that went on after its request was answered was cut off or failed as the app stopped");
        }
    }

    /// <summary>The work of one request: says from when on that may be answered, and learns whether it was.</summary>
    public sealed class Work
    {
        private readonly StorageOperations _operations;
        private readonly EarlyAnswer _early = new();
        private readonly TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile Pending? _pending;

        internal Work(StorageOperations operations) => _operations = operations;

        private sealed record Pending(Func<StorageOperation?> Operation, bool IsUnderWay, Func<IActionResult> Answer);

        /// <summary>Whether the request was answered before this ended: nothing of it may be used any more.</summary>
        public bool IsAnswered => _early.IsGiven;

        /// <summary>
        /// The request may be answered with <paramref name="answer"/> from when the operation is under way: its beginning was told, or it waits
        /// for something else. Until then it is only being checked, and may still be refused.
        /// </summary>
        public void MayBeAnswered(StorageOperation operation, Func<IActionResult> answer) => _pending = new Pending(() => operation, false, answer);

        /// <summary>The request may be answered with <paramref name="answer"/> from now on: all that could be refused was checked.</summary>
        /// <param name="operationId">The operation that is begun for it (by this id), if one is.</param>
        public void MayBeAnswered(Guid? operationId, Func<IActionResult> answer)
            => _pending = new Pending(() => operationId is { } id ? _operations.Find(id) : null, true, answer);

        /// <summary>To be called when all is done, before what depends on it: whether the request was answered before (completely, by then).</summary>
        public async Task<bool> EndAsync()
        {
            if (!_early.EndWork())
                return false;
            await _answered.Task;
            return true;
        }

        internal bool IsUnderWay => _pending is { } pending
            && (pending.IsUnderWay || (pending.Operation() is { } operation && (operation.IsAnnounced || operation.Work.Status.IsWaiting)));

        internal IActionResult? TryAnswer()
        {
            Pending pending = _pending!;
            // (The operation first: one that just ended told nobody else how, so the request is answered with it)
            if (pending.Operation() is { } operation ? !_operations.TryGoOnAlone(operation) : !pending.IsUnderWay)
                return null;
            if (!_early.TryGive())
                return null;
            try
            {
                // (One that began just now, and didn't see yet that this is answered)
                if (pending.Operation() is { } begunMeanwhile)
                    _ = _operations.TryGoOnAlone(begunMeanwhile);
                return pending.Answer();
            }
            finally
            {
                _answered.SetResult();
            }
        }
    }
}
