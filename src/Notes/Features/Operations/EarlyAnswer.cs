namespace Notes.Features.Operations;

/// <summary>
/// Whether the request that asked for some work was answered before that ended. Settled once, by whichever comes first: the answer
/// (<see cref="TryGive"/>) or the end of the work (<see cref="EndWork"/>), so that how it ended is told exactly once.
/// </summary>
public sealed class EarlyAnswer
{
    private const int Open = 0, Given = 1, WorkEnded = 2;

    private int _state = Open;

    /// <summary>Whether the request is answered now, before the work ended. False if that ended first: the request gets its result.</summary>
    public bool TryGive() => Interlocked.CompareExchange(ref _state, Given, Open) == Open;

    /// <summary>The work ended: whether its request was answered before.</summary>
    public bool EndWork() => Interlocked.CompareExchange(ref _state, WorkEnded, Open) == Given;

    public bool IsGiven => Volatile.Read(ref _state) == Given;
}
