namespace Notes.Features.Components.Upload;

/// <summary>
/// What is known in memory of one upload: which of its parts is being written, and how putting it in place goes or went. What was received is
/// in its file (<see cref="PartPath"/>), so a restart only forgets the rest.
/// </summary>
internal sealed class UploadInProgress(string partPath, DateTime now)
{
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _turn = new(1, 1);
    private CancellationTokenSource? _newestPart;
    private volatile Task<string?>? _placing;
    private volatile bool _isAborted;
    private long _lastUsedTicks = now.Ticks;

    /// <summary>The file its parts are collected in.</summary>
    public string PartPath { get; set; } = partPath;

    /// <summary>
    /// Putting it in place, from when the whole file is there: the virtual path it got, null if it was gone. Null while parts are missing.
    /// </summary>
    public Task<string?>? Placing => _placing;

    public bool IsAborted => _isAborted;

    /// <summary>Whether something works on it now, so that it isn't stale however old it is.</summary>
    public bool IsBusy => _turn.CurrentCount == 0 || _placing is { IsCompleted: false };

    public DateTime LastUsed
    {
        get => new(Interlocked.Read(ref _lastUsedTicks), DateTimeKind.Utc);
        set => Interlocked.Exchange(ref _lastUsedTicks, value.Ticks);
    }

    /// <summary>
    /// Waits until this part may be written, one at a time. The newest one counts: one that is being written (whose request may have been cut
    /// off without the server noticing) is ended for it. Null if a newer one came while this one waited.
    /// </summary>
    public async Task<PartTurn?> TakeTurnAsync()
    {
        CancellationTokenSource mine = new();
        CancellationTokenSource? before;
        lock (_lock)
        {
            before = _newestPart;
            _newestPart = mine;
        }
        before?.Cancel();

        await _turn.WaitAsync();
        if (!mine.IsCancellationRequested)
            return new PartTurn(_turn, mine.Token);
        _ = _turn.Release();
        return null;
    }

    /// <summary>All of it is there: puts it in place, apart from the request that is being answered. (In the turn of its last part.)</summary>
    public void Place(Func<Task<string?>> place)
    {
        // (Nothing of the request's flow goes along, which may end first: not its lookups, nor what it holds)
        using (ExecutionContext.SuppressFlow())
            // (The lock: it may have failed already before it is kept here, see PlaceAgainLater)
            lock (_lock)
                _placing = Task.Run(place);
    }

    /// <summary>It didn't work, for a reason that may be gone the next time: the last part can be sent again.</summary>
    public void PlaceAgainLater()
    {
        lock (_lock)
            _placing = null;
    }

    /// <summary>It is refused for good, which is told to who asks later, too.</summary>
    public void Refuse(Exception why)
    {
        Task<string?> refused = Task.FromException<string?>(why);
        _ = refused.Exception; // (seen, whether anybody asks or not)
        _placing = refused;
    }

    /// <summary>Ends what is being written of it. If it is being put in place, that ends before its last step.</summary>
    public void Abort()
    {
        _isAborted = true;
        lock (_lock)
            _newestPart?.Cancel();
    }

    /// <summary>The right to write one part, until it is disposed.</summary>
    /// <param name="Superseded">Cancelled when a newer part comes, or the upload is aborted.</param>
    internal sealed class PartTurn(SemaphoreSlim turn, CancellationToken superseded) : IDisposable
    {
        public CancellationToken Superseded { get; } = superseded;

        public void Dispose() => turn.Release();
    }
}
