using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders;

/// <summary>An archived folder being unzipped: how far it got, and how it ended.</summary>
public sealed class UnzipJob(CancellationToken stopping = default)
{
    /// <summary>How far it got, and what stops it (the app stopping, or who cancels it): nothing is unzipped then.</summary>
    public WorkProgress Work { get; } = new(WorkSteps.Unzipping, stopping);

    private bool _isShared;

    /// <summary>
    /// Whether something else waits for it too, besides what it was started for: cancelling that doesn't stop it then.
    /// </summary>
    internal bool IsShared
    {
        get => Volatile.Read(ref _isShared);
        set => Volatile.Write(ref _isShared, value);
    }

    /// <summary>Done once it is unzipped (and mounted). Null if it worked, otherwise why not (for the log; the user is told less).</summary>
    public Task<string?> Finished { get; internal set; } = Task.FromResult<string?>(null);

    /// <summary>
    /// The folder whose password it needs, if it ended because its archive is encrypted and the password isn't known (nobody unlocked it
    /// since the app started, or it was changed): whoever opens it is asked for it.
    /// </summary>
    public string? NeedsPasswordOf { get; internal set; }
}
