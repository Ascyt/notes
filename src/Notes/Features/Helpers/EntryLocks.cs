using Notes.Features.Bridges;

namespace Notes.Features.Helpers;

/// <summary>
/// The locks of the entries (files and folders, by physical path), held by every operation that adds, removes, renames or writes entries
/// (create, upload, rename, copy, move, delete, saving a file or a configuration, turning archiving on and off) for as long as it checks
/// permissions and then acts on them. A lock of a folder covers everything in it: two locks clash only where one path is the other or inside
/// it. So nothing can appear in a folder between a move or delete checking everything inside it and moving or deleting it, a configuration
/// (which decides the permissions of all that is below it) can't change under an operation below it, and operations in different places run
/// at the same time. Changes made to the files outside of the app are not covered.
/// </summary>
/// <remarks>
/// <para>
/// A path in the unzipped copy of an archived folder, or in a bridge, counts as where it is mounted: a lock of a folder covers its copy too,
/// whichever of the two paths an operation found.
/// </para>
/// <para>
/// All paths of an operation are taken at once (<see cref="EnterAsync(string[])"/>), in the order the operations asked: a later one never
/// overtakes an earlier one it clashes with. What an operation holds also counts for what it calls (the locks follow its async flow, also into
/// the tasks it starts while it holds them), so what it calls asks again for nothing it holds. Taking more than it holds while it holds some
/// is only done without waiting (<see cref="TryEnter"/>, archiving that reaches beyond what was asked): two operations that each held one path
/// and waited for the other's would wait forever. The one exception are the settings that a transfer changes at its end
/// (<see cref="EnterAheadAsync"/>).
/// </para>
/// </remarks>
public sealed class EntryLocks(EntryLocations locations)
{
    private readonly Lock _lock = new();
    private readonly List<Holding> _held = [];
    private readonly List<Holding> _waiting = [];

    /// <summary>
    /// How long what a request asks for waits, unless it is an operation that can be cancelled, before it is refused
    /// (<see cref="EnterOrRefuseAsync"/>). Real time: this is how long a person waits.
    /// </summary>
    public TimeSpan RefusesAfter { get; set; } = TimeSpan.FromSeconds(5);

    // What the async flow holds (also what it waits for, which counts once it is granted)
    private readonly AsyncLocal<Holding[]?> _ownedHere = new();

    /// <summary>
    /// Waits until the paths (physical) are locked, all together; dispose the result to let them go. A request that goes away doesn't end the
    /// wait, on purpose: once an operation started waiting it is carried out. Only who cancels it does (<see cref="EnterAsync(IEnumerable{string},
    /// WorkProgress?)"/>).
    /// </summary>
    public Task<IDisposable> EnterAsync(params string[] physicalPaths) => EnterAsync((IEnumerable<string>)physicalPaths);

    /// <inheritdoc cref="EnterAsync(string[])"/>
    /// <param name="work">
    /// What they are locked for, if it is an operation: told that it waits, and for which other one; cancelling it ends the wait (with an
    /// <see cref="OperationCanceledException"/>).
    /// </param>
    // (Not async: what the flow holds is set in the caller's flow, which an async method's own flow wouldn't hand back)
    public Task<IDisposable> EnterAsync(IEnumerable<string> physicalPaths, WorkProgress? work = null)
        => Enter(physicalPaths, work, isAhead: false, refusesAfter: null);

    /// <summary>
    /// As <see cref="EnterAsync(string[])"/>, but gives up after <see cref="RefusesAfter"/>: what holds the paths may take very long, and nobody
    /// could cancel this wait.
    /// </summary>
    /// <exception cref="EntriesBusyException">If something else still holds them then.</exception>
    public Task<IDisposable> EnterOrRefuseAsync(params string[] physicalPaths)
        => Enter(physicalPaths, work: null, isAhead: false, RefusesAfter);

    /// <summary>
    /// Locks more than the flow holds already, waiting only for what is held now, not for what waits (some of that waits for this flow, and would
    /// never let it go on). Only for the settings of the directories that a transfer puts entries into or takes them from, at its end: whoever
    /// holds those waits for nothing else, so two of these never wait for each other. (Something that holds a whole directory with the settings
    /// in it can't be there: it would clash with the entry in that directory that the transfer holds.)
    /// </summary>
    /// <param name="work">As for <see cref="EnterAsync(IEnumerable{string}, WorkProgress?)"/>.</param>
    public Task<IDisposable> EnterAheadAsync(IEnumerable<string> physicalPaths, WorkProgress work)
        => Enter(physicalPaths, work, isAhead: true, refusesAfter: null);

    private Task<IDisposable> Enter(IEnumerable<string> physicalPaths, WorkProgress? work, bool isAhead, TimeSpan? refusesAfter)
    {
        string[] keys = KeysOf(physicalPaths);
        Holding[] owned = OwnedHere();
        if (IsCovered(keys, owned))
            return Task.FromResult<IDisposable>(NothingHeld.Instance);

        Holding holding = new(this, keys, owned, work, isAhead);
        _ownedHere.Value = [.. owned, holding];
        lock (_lock)
        {
            if (!MustWait(holding, _waiting))
            {
                Grant(holding);
                return holding.Granted.Task;
            }
            _waiting.Add(holding);
        }
        if (work is not null)
        {
            CancellationTokenRegistration giveUp = work.Token.Register(() =>
                GiveUp(holding, () => holding.Granted.TrySetCanceled(work.Token)));
            _ = holding.Granted.Task.ContinueWith(_ => giveUp.Dispose(), TaskScheduler.Default);
        }
        if (refusesAfter is { } patience)
            _ = Task.Delay(patience).ContinueWith(_ =>
                GiveUp(holding, () => holding.Granted.TrySetException(new EntriesBusyException(holding.WaitsForId))), TaskScheduler.Default);
        return holding.Granted.Task;
    }

    /// <summary>Ends the wait of one that was cancelled or refused: those behind it may go on now.</summary>
    private void GiveUp(Holding holding, Action end)
    {
        lock (_lock)
        {
            if (!_waiting.Remove(holding))
                return;
            GrantWaiting();
        }
        end();
    }

    /// <summary>
    /// Locks the path (physical) if that is possible now, without waiting; null if another operation holds it (or waits for it first). Nothing
    /// more is held if the flow holds it already.
    /// </summary>
    public IDisposable? TryEnter(string physicalPath)
    {
        string[] keys = KeysOf([physicalPath]);
        Holding[] owned = OwnedHere();
        if (IsCovered(keys, owned))
            return NothingHeld.Instance;

        Holding holding = new(this, keys, owned);
        lock (_lock)
        {
            if (ClashingOf(holding, _held) is not null || ClashingOf(holding, _waiting) is not null)
                return null;
            Grant(holding);
        }
        _ownedHere.Value = [.. owned, holding];
        return holding;
    }

    /// <summary>
    /// Whether something else holds just this path (physical), or something in it: a name that an entry is being copied to, where nothing is yet.
    /// </summary>
    public bool IsHeldElsewhere(string physicalPath)
    {
        string key = KeyOf(physicalPath);
        Holding[] owned = OwnedHere();
        lock (_lock)
            return _held.Any(holding => !owned.Contains(holding) && holding.Keys.Any(held => IsSameOrInside(held, key)));
    }

    /// <summary>Whether the async flow holds the path (physical), or a folder it is in.</summary>
    public bool IsHeldHere(string physicalPath) => IsCovered(KeysOf([physicalPath]), OwnedHere());

    // Under the lock
    private void Grant(Holding holding)
    {
        _held.Add(holding);
        // What is changed while it is held changes entries: requests look at the disk again, until it is let go and after
        RequestLookups.ChangingEntries();
        _ = holding.Granted.TrySetResult(holding);
    }

    private void Release(Holding holding)
    {
        lock (_lock)
        {
            if (!_held.Remove(holding))
                return;
            RequestLookups.EntriesChanged();
            GrantWaiting();
        }
    }

    // Under the lock. The waiting ones in the order they came: each that clashes with nothing held, nor with one before it that still waits.
    private void GrantWaiting()
    {
        List<Holding> stillWaiting = [];
        foreach (Holding waiting in _waiting)
        {
            if (MustWait(waiting, stillWaiting))
            {
                stillWaiting.Add(waiting);
                continue;
            }
            waiting.Work?.EndWaiting();
            Grant(waiting);
        }
        _waiting.Clear();
        _waiting.AddRange(stillWaiting);
    }

    // Under the lock. Whether it waits for one that is held, or for one that waits before it; its work is told for which.
    private bool MustWait(Holding holding, List<Holding> before)
    {
        if ((ClashingOf(holding, _held) ?? (holding.IsAhead ? null : ClashingOf(holding, before))) is not { } other)
            return false;
        holding.WaitsForId = other.Work?.OperationId;
        holding.Work?.BeginWaiting(forId: other.Work?.OperationId);
        return true;
    }

    // (What the same flow holds never clashes: it already has it)
    private static Holding? ClashingOf(Holding holding, List<Holding> others)
        => others.FirstOrDefault(other => other != holding && !holding.OwnedBefore.Contains(other)
                                 && holding.Keys.Any(key => other.Keys.Any(otherKey => IsSameOrInside(key, otherKey) || IsSameOrInside(otherKey, key))));

    private static bool IsCovered(string[] keys, Holding[] owned)
        => keys.All(key => owned.Any(holding => holding.Keys.Any(held => IsSameOrInside(key, held))));

    // Only what is granted and not let go of yet (a task started while it was held may outlive it)
    private Holding[] OwnedHere() => [.. (_ownedHere.Value ?? []).Where(holding => holding.IsActive)];

    private string[] KeysOf(IEnumerable<string> physicalPaths) => [.. physicalPaths.Select(KeyOf).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The path as the tree has it: one in an unzipped copy or a bridge as where that is mounted (again for one mounted in another).</summary>
    private string KeyOf(string physicalPath)
    {
        string path = Normalize(physicalPath);
        for (bool moved = true; moved;)
        {
            moved = false;
            // The innermost first: a copy is in the _/temp of its location
            foreach (EntryLocation location in locations.All.Where(location => location.MountPath is not null)
                         .OrderByDescending(location => location.PhysicalPath.Length))
            {
                if (!IsSameOrInside(path, location.PhysicalPath))
                    continue;
                string mounted = Normalize(Path.Combine(location.MountPath!, Path.GetRelativePath(location.PhysicalPath, path)));
                if (string.Equals(mounted, path, StringComparison.OrdinalIgnoreCase))
                    continue;
                path = mounted;
                moved = true;
                break;
            }
        }
        return path;
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsSameOrInside(string inner, string outer)
        => string.Equals(inner, outer, StringComparison.OrdinalIgnoreCase)
           || inner.StartsWith(Path.EndsInDirectorySeparator(outer) ? outer : outer + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private sealed class Holding(EntryLocks locks, string[] keys, Holding[] ownedBefore, WorkProgress? work = null,
        bool isAhead = false) : IDisposable
    {
        private int _released;

        public string[] Keys { get; } = keys;

        /// <summary>What the flow held when it asked for this.</summary>
        public Holding[] OwnedBefore { get; } = ownedBefore;

        /// <summary>What it is for, if that is an operation.</summary>
        public WorkProgress? Work { get; } = work;

        /// <summary>Whether it waits only for what is held (<see cref="EnterAheadAsync"/>).</summary>
        public bool IsAhead { get; } = isAhead;

        /// <summary>The operation it waits for, as far as that is known (under the lock).</summary>
        public Guid? WaitsForId { get; set; }

        public TaskCompletionSource<IDisposable> Granted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsActive => Granted.Task.IsCompletedSuccessfully && Volatile.Read(ref _released) == 0;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                locks.Release(this);
        }
    }

    private sealed class NothingHeld : IDisposable
    {
        public static readonly NothingHeld Instance = new();

        public void Dispose()
        {
        }
    }
}
