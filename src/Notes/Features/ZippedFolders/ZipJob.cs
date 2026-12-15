using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// An archived folder being zipped (from when zipping takes its gate, waiting for what uses it included): how far it got, what stops it, and
/// that opening the folder does, where it may.
/// </summary>
internal sealed class ZipJob(bool stopsWhenOpened, CancellationToken outer) : IDisposable
{
    /// <summary>
    /// Cancelled in the list of operations, it stops whatever waits for it (a move or a delete then fails as "in use"), until the new archive
    /// took the old one's place.
    /// </summary>
    public WorkProgress Work { get; } = new(WorkSteps.Zipping, outer);

    /// <summary>Whether it was stopped as the folder was opened (<see cref="StopBecauseOpened"/>).</summary>
    public bool WasOpened { get; private set; }

    /// <summary>
    /// Stops it, if it may be stopped for that (not a zipping that a move or a delete waits for). Past the point where the new archive took
    /// the old one's place this changes nothing: it finishes.
    /// </summary>
    public void StopBecauseOpened()
    {
        if (!stopsWhenOpened || Work.Token.IsCancellationRequested)
            return;
        // (Said first: it may have stopped by the time cancelling returns)
        WasOpened = true;
        if (!Work.TryCancel())
            WasOpened = false;
    }

    public void Dispose() => Work.Dispose();
}
