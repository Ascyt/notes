using System.Collections.Concurrent;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;
using static Notes.Features.Helpers.PhysicalPaths;

namespace Notes.Features.ZippedFolders;

/// <summary>What is known of one archived folder while the app runs (<see cref="FolderStates"/>).</summary>
internal sealed class FolderState
{
    /// <summary>Held while it is zipped or unzipped.</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>The operation that holds the gate, for what waits for it (null: none, or held only for a moment).</summary>
    public WorkProgress? HeldBy;

    /// <summary>The requests (and others) using the unzipped copy now.</summary>
    public int Users;

    /// <summary>When it was last used (by the app's clock, in ticks).</summary>
    public long LastUsedTicks;

    /// <summary>The unzipping that runs or ran last; a new one is started once that has ended.</summary>
    public UnzipJob? Unzipping;

    /// <summary>The zipping that runs now (null otherwise).</summary>
    public ZipJob? Zipping;

    /// <summary>
    /// What is in it is on its way: its unzipped copy is being taken along to (or from) here (<see cref="UnzippedCopyMover"/>), or it goes back
    /// into the folder, as archiving is turned off (<see cref="ArchivingSwitch"/>). Whoever needs it waits, rather than finding the folder empty.
    /// </summary>
    public bool IsMoving;

    /// <summary>Why zipping it failed the last time, until it works: the job tries again every minute, which isn't told anew.</summary>
    public OperationReason? LastFailure;

    /// <summary>The archive that couldn't be opened, until it is unzipped or another one is tried.</summary>
    public UnopenedArchive? Unopened;

    /// <summary>The password of its archive that an admin typed, for the next unzipping only.</summary>
    public string? TypedPassword;

    /// <summary>Its archiving is turned off, and its archive couldn't be unzipped into place.</summary>
    public bool CouldNotBeTurnedOff;

    /// <summary>
    /// Turning its archiving off was cancelled while the configuration stayed saved (one of several): the job doesn't try again, which would
    /// undo the cancelling, only the next start or soft restart (or saving a configuration) does.
    /// </summary>
    public bool TurningOffCancelled;

    /// <summary>Why turning its archiving off failed the last time, until it works: the job tries again, which isn't told anew.</summary>
    public OperationReason? LastTurningOffFailure;

    /// <summary>Its unzipped copy was gone, until an admin confirms that they know.</summary>
    public bool LostItsCopy;
}

/// <summary>An archive that couldn't be opened: not tried again until it is another one, or the folder's password is.</summary>
internal sealed record UnopenedArchive(FolderProblemKind Kind, ArchiveStamp Archive, string? PasswordHash);

/// <summary>
/// What the app keeps in memory about each archived folder while it runs: its gate (held while it is zipped or unzipped), what uses it, and what
/// went wrong with it the last time. By the physical path of the folder (where its archive and configuration are).
/// </summary>
public sealed class FolderStates(ArchivesConfig settings, TimeProvider time)
{
    private readonly ConcurrentDictionary<string, FolderState> _states = new(StringComparer.OrdinalIgnoreCase);

    internal FolderState StateOf(string folderPath)
        => _states.GetOrAdd(Normalize(folderPath), _ => new FolderState());

    /// <summary>What is known of the folder, or null if nothing is (most directories have nothing to do with archives).</summary>
    internal FolderState? Find(string folderPath) => _states.GetValueOrDefault(Normalize(folderPath));

    /// <summary>
    /// Waits for the gate of the folder. What waits for it (if it is an operation) is told so, and for which other one; cancelling it ends the
    /// wait, with an <see cref="OperationCanceledException"/>.
    /// </summary>
    internal static async Task EnterGateAsync(FolderState state, WorkProgress? work)
    {
        if (state.Gate.Wait(0))
            return;
        work?.BeginWaiting(forId: Volatile.Read(ref state.HeldBy)?.OperationId);
        await state.Gate.WaitAsync(work?.Token ?? CancellationToken.None);
        work?.EndWaiting();
    }

    internal static void LeaveGate(FolderState state)
    {
        Volatile.Write(ref state.HeldBy, null);
        _ = state.Gate.Release();
    }

    /// <summary>How long zipping waits for what uses a folder, before it gives up (and the folder stays unzipped).</summary>
    internal static readonly TimeSpan MaxWaitForUses = TimeSpan.FromSeconds(30);

    internal bool IsIdle(FolderState state)
        => Volatile.Read(ref state.Users) == 0
           && time.GetUtcNow().UtcTicks - Interlocked.Read(ref state.LastUsedTicks) >= TimeSpan.FromMinutes(settings.ZipAfterMinutes).Ticks;
}
