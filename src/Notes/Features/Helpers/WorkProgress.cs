using System.Buffers;

namespace Notes.Features.Helpers;

/// <summary>
/// How far one piece of long work got, and what stops it: the work says which of its steps it begins and what it got done, the pages are told
/// its <see cref="Status"/>, and whoever may cancel it does with <see cref="TryCancel"/>. Nothing else tells how far something got. Specified in
/// docs/development/storage-operations.md ("Steps and bars", "Cancelling").
/// </summary>
/// <remarks>
/// Used from several threads: the work runs on one, the status is read on others. Nothing is called while its lock is held, so that it can be
/// used under any other lock.
/// </remarks>
public sealed class WorkProgress : IDisposable
{
    /// <summary>What a file counts as besides its bytes (opening it, its entry in an archive), so that many small files move the bar too.</summary>
    private const long BytesPerFile = 4096;

    private readonly Lock _lock = new();
    private readonly IReadOnlyList<string> _steps;
    private readonly CancellationTokenSource _stop;

    private int _step;
    private string _phase;
    private int _files;
    private int _totalFiles;
    private long _bytes;
    private long _totalBytes;
    private string? _waiting;
    private Guid? _waitsForId;
    private bool _isFinishing;
    private bool _isCancelled;
    private bool _isStoppedBySwitch;
    private bool _stopsOnceItCan;

    /// <param name="steps">Its steps (<see cref="WorkSteps"/>), which stay the same while it runs.</param>
    /// <param name="stopping">Also stops it (the app stopping, or what it is a part of being cancelled).</param>
    public WorkProgress(IReadOnlyList<string> steps, CancellationToken stopping = default)
    {
        _steps = steps;
        _phase = steps[0];
        _stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        // (Kept, as the source gives none any more once it is disposed)
        Token = _stop.Token;
    }

    /// <summary>The work of nobody who looks at it, or cancels it otherwise than with the token.</summary>
    public static WorkProgress Unseen(CancellationToken stopping = default) => new([""], stopping);

    /// <summary>Told each time it got further, from the thread that works.</summary>
    public event Action? Changed;

    /// <summary>The operation it is (<see cref="Operations.StorageOperation.Id"/>), for what waits for it.</summary>
    public Guid? OperationId { get; internal set; }

    // ---- Stopping it

    /// <summary>Cancelled once it is to stop, also by what it was given as <c>stopping</c>.</summary>
    public CancellationToken Token { get; }

    /// <summary>Whether it was cancelled itself (<see cref="TryCancel"/>), not only with the app or what it is a part of.</summary>
    public bool IsCancelled
    {
        get
        {
            lock (_lock)
                return _isCancelled;
        }
    }

    /// <summary>
    /// Whether it was cancelled as storage operations were switched off, not by someone who doesn't want it: what the app does by itself is
    /// done once they are on again.
    /// </summary>
    public bool IsStoppedBySwitch
    {
        get
        {
            lock (_lock)
                return _isStoppedBySwitch;
        }
    }

    /// <summary>Cancels it, unless it is past the point where it can be. Whether it is cancelled now.</summary>
    /// <param name="bySwitch">See <see cref="IsStoppedBySwitch"/>. One that can't be cancelled now is then once it can be again.</param>
    public bool TryCancel(bool bySwitch = false)
    {
        lock (_lock)
        {
            if (_isFinishing)
            {
                _stopsOnceItCan |= bySwitch;
                return false;
            }
            // (Cancelled by someone before: that stays the reason)
            _isStoppedBySwitch |= bySwitch && !_isCancelled;
            _isCancelled = true;
        }
        try
        {
            _stop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ended meanwhile
        }
        return true;
    }

    /// <summary>Throws an <see cref="OperationCanceledException"/> if it is to stop, unless it is past the point where it can.</summary>
    public void ThrowIfCancelled()
    {
        lock (_lock)
            if (_isFinishing)
                return;
        Token.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// From here on it finishes, whoever wants to cancel it: what comes next can't be undone, or is as good as done. Throws an
    /// <see cref="OperationCanceledException"/> if it is to stop by now.
    /// </summary>
    public void Finish()
    {
        lock (_lock)
        {
            if (!_isCancelled && !Token.IsCancellationRequested)
                _isFinishing = true;
        }
        if (!IsFinishing)
            throw new OperationCanceledException(Token);
        Changed?.Invoke();
    }

    /// <summary>It can be cancelled again: what it had begun to finish was undone, and is done in another way.</summary>
    public void CanBeCancelledAgain()
    {
        bool stopsNow;
        lock (_lock)
        {
            _isFinishing = false;
            stopsNow = _stopsOnceItCan;
        }
        if (stopsNow)
            _ = TryCancel(bySwitch: true);
    }

    private bool IsFinishing
    {
        get
        {
            lock (_lock)
                return _isFinishing;
        }
    }

    // ---- What it does

    /// <summary>
    /// Begins the step (one of those it was made with; those before it that were not begun had nothing to do). With how much there is to do in
    /// it, where that is known: <see cref="Add"/> then says how much of it is done.
    /// </summary>
    /// <param name="shownAs">What it is called, where that is something more exact (encrypting, for writing).</param>
    public void Begin(string step, int files = 0, long bytes = 0, string? shownAs = null)
    {
        lock (_lock)
        {
            // (What a part of the work does isn't a step where there is none for it: it shows within the one it is at)
            for (int i = _step; i < _steps.Count; i++)
                if (_steps[i] == step)
                    _step = i;
            _phase = shownAs ?? step;
            (_files, _totalFiles, _bytes, _totalBytes) = (0, files, 0, bytes);
            _waiting = null;
        }
        Changed?.Invoke();
    }

    /// <summary>How much there is to do in the step, where that is only known once it began.</summary>
    public void SetTotal(int files, long bytes = 0)
    {
        lock (_lock)
            (_totalFiles, _totalBytes) = (files, bytes);
        Changed?.Invoke();
    }

    /// <summary>So much more of the step is done.</summary>
    public void Add(int files = 0, long bytes = 0)
    {
        lock (_lock)
        {
            _files += files;
            _bytes += bytes;
        }
        Changed?.Invoke();
    }

    /// <summary>It waits (which is no step), until <see cref="EndWaiting"/> or its next step. Again while it waits: now for something else.</summary>
    /// <param name="phase"><see cref="WorkPhases.Waiting"/> or <see cref="WorkPhases.InUse"/>.</param>
    /// <param name="forId">The operation it waits for, where that is known.</param>
    public void BeginWaiting(string phase = WorkPhases.Waiting, Guid? forId = null)
    {
        lock (_lock)
            (_waiting, _waitsForId) = (phase, forId);
        Changed?.Invoke();
    }

    public void EndWaiting()
    {
        lock (_lock)
            _waiting = null;
        Changed?.Invoke();
    }

    public WorkStatus Status
    {
        get
        {
            lock (_lock)
            {
                if (_waiting is not null)
                    return new WorkStatus(_waiting, _step + 1, _steps.Count) { IsWaiting = true, WaitsForId = _waitsForId };

                // (What there was to do was only measured: never more than that is told as done)
                long total = _totalBytes + _totalFiles * BytesPerFile;
                long done = Math.Min(_bytes, _totalBytes) + Math.Min(_files, _totalFiles) * BytesPerFile;
                return new WorkStatus(_phase, _step + 1, _steps.Count, total == 0 ? null : (double)done / total, Math.Min(_files, _totalFiles),
                    _totalFiles, Math.Min(_bytes, _totalBytes), _totalBytes) { IsFinishing = _isFinishing };
            }
        }
    }

    // ---- Copying, in steps that can be stopped

    /// <summary>Copies what is left in the stream, counting its bytes; stops in the middle of it if it is cancelled.</summary>
    public void Copy(Stream source, Stream target)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            for (int read; (read = source.Read(buffer)) > 0;)
            {
                ThrowIfCancelled();
                target.Write(buffer, 0, read);
                Add(bytes: read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private const int CopyBufferSize = 1 << 20;

    public void Dispose() => _stop.Dispose();
}
