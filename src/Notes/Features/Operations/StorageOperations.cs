using System.Collections.Concurrent;
using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;

namespace Notes.Features.Operations;

/// <summary>What a <see cref="StorageOperation"/> is, for its title.</summary>
public enum OperationKind
{
    /// <summary>An archived folder being zipped.</summary>
    Zipping,

    /// <summary>An archived folder being unzipped.</summary>
    Unzipping,

    /// <summary>An archive being made to be downloaded.</summary>
    PreparingDownload,

    /// <summary>An uploaded archive being unzipped into a folder.</summary>
    UnzippingUpload,

    Copying,
    Moving,
    Deleting,

    /// <summary>What zipping or unzipping left when the app stopped being overwritten and deleted (at the start, in the background).</summary>
    DeletingLeftovers
}

/// <summary>How an operation ended.</summary>
public enum OperationOutcome
{
    Done,

    /// <summary>Cancelled, or stopped before it was done without anything going wrong (a zipping stopped as the folder was opened).</summary>
    Stopped,

    Failed
}

/// <summary>An operation began (<see cref="Outcome"/> null) or ended, for <see cref="StorageOperations.Happened"/>.</summary>
public sealed record OperationEvent(StorageOperation Operation, OperationOutcome? Outcome);

/// <summary>
/// A <see cref="StorageOperation"/> from <see cref="StorageOperations.Begin"/> until it is disposed, which ends it. How it ended is said with
/// <see cref="EndAs"/> first; without it, it ended <see cref="OperationOutcome.Done"/> (or <see cref="OperationOutcome.Stopped"/>, if it was
/// told to stop).
/// </summary>
public sealed class RunningOperation : IDisposable
{
    private readonly Action<OperationOutcome> _end;
    private OperationOutcome? _outcome;
    private int _ended;

    internal RunningOperation(StorageOperation operation, Action<OperationOutcome> end)
    {
        Operation = operation;
        _end = end;
    }

    public StorageOperation Operation { get; }

    /// <summary>How it ended, said before it is disposed.</summary>
    public void EndAs(OperationOutcome outcome) => _outcome = outcome;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) == 0)
            _end(_outcome ?? (Operation.IsCancelled ? OperationOutcome.Stopped : OperationOutcome.Done));
    }
}

/// <summary>
/// Work on the storage that is running now (for the list of <see cref="OperationsLiveUpdates"/>): what it is, where (a physical path, whose readers
/// may see it), who started it (null: the app itself), how far it got and what it is doing, and how to stop it.
/// </summary>
public sealed class StorageOperation
{
    private readonly Func<double> _progress;
    private readonly Func<WorkStatus?> _status;
    private readonly Action _cancel;
    private readonly Action _changed;
    private int _cancelled;

    internal StorageOperation(OperationKind kind, string physicalPath, string virtualPath, ClaimsPrincipal? user, DateTimeOffset started,
        Func<double> progress, Func<WorkStatus?> status, Action cancel, bool adminsOnly, Action changed, IReadOnlyList<string> alsoAt)
    {
        Kind = kind;
        AlsoAt = alsoAt;
        AdminsOnly = adminsOnly;
        PhysicalPath = physicalPath;
        VirtualPath = virtualPath;
        IsOfFile = File.Exists(physicalPath);
        UserId = user?.FindFirst(UserClaims.UserId)?.Value;
        UserName = user?.FindFirst(UserClaims.UserName)?.Value ?? UserId;
        Started = started;
        _progress = progress;
        _status = status;
        _cancel = cancel;
        _changed = changed;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public OperationKind Kind { get; }

    /// <summary>
    /// Whether only admins see it, wherever it runs: for work that says something about how the site is run (what a crash left), not about
    /// the entries.
    /// </summary>
    public bool AdminsOnly { get; }

    public string PhysicalPath { get; }

    /// <summary>
    /// Where it is, as the user sees it, from when it began: what it works on may be somewhere else on disk meanwhile (an archived folder's
    /// unzipped copy is no longer mounted while it is zipped), its address isn't.
    /// </summary>
    public string VirtualPath { get; }

    /// <summary>
    /// The virtual paths of what else it works on, besides <see cref="VirtualPath"/>: what a copy, move or delete takes (its sources), for the
    /// pages that have them open.
    /// </summary>
    public IReadOnlyList<string> AlsoAt { get; }

    /// <summary>Whether it is of a file (an uploaded archive), not a directory.</summary>
    public bool IsOfFile { get; }

    /// <summary>Who started it; null if the app did (zipping idle folders, going on after a restart).</summary>
    public string? UserId { get; }

    public string? UserName { get; }
    public DateTimeOffset Started { get; }
    public double Progress => _progress();
    public WorkStatus? Status => _status();

    /// <summary>Whether it was told to stop (it may take a moment, or be past the point where it can).</summary>
    public bool IsCancelled => Volatile.Read(ref _cancelled) != 0;

    public void Cancel()
    {
        if (Interlocked.Exchange(ref _cancelled, 1) != 0)
            return;
        _cancel();
        _changed();
    }
}

/// <summary>
/// The <see cref="StorageOperation"/>s running now, in memory. Each long piece of work registers itself (<see cref="Begin"/>) for as long as it
/// runs. Who started it is the user of the request it starts in, if any.
/// </summary>
public sealed class StorageOperations(IHttpContextAccessor accessor, TimeProvider time, IPathService path, OperationTexts texts)
{
    private readonly ConcurrentDictionary<Guid, StorageOperation> _running = new();

    /// <summary>One began, ended or was told to stop (how far one got changes all the time, and says nothing here).</summary>
    public event Action? Changed;

    /// <summary>One began or ended (with how), after <see cref="Changed"/>.</summary>
    public event Action<OperationEvent>? Happened;

    /// <summary>
    /// Registers work that runs from now until the result is disposed. <paramref name="user"/> is who started it; by default the user of the
    /// request this is called in (none outside of one: the app).
    /// </summary>
    /// <param name="cancel">Stops it (as soon as it safely can; past the point where it can't, it finishes).</param>
    /// <param name="adminsOnly">See <see cref="StorageOperation.AdminsOnly"/>.</param>
    /// <param name="alsoAt">See <see cref="StorageOperation.AlsoAt"/>.</param>
    public RunningOperation Begin(OperationKind kind, string physicalPath, Func<double> progress, Func<WorkStatus?> status, Action cancel,
        ClaimsPrincipal? user = null, bool adminsOnly = false, IReadOnlyList<string>? alsoAt = null)
    {
        user ??= accessor.HttpContext?.User is { Identity.IsAuthenticated: true } requester ? requester : null;
        if (user is { Identity.IsAuthenticated: false })
            user = null;
        string virtualPath = path.ToVirtualPath(physicalPath) is var shown and not "." ? shown : "";
        StorageOperation operation = new(kind, physicalPath, virtualPath, user, time.GetUtcNow(), progress, status, cancel, adminsOnly,
            () => Changed?.Invoke(), [.. (alsoAt ?? []).Select(other => other.Trim('/'))]);
        _running[operation.Id] = operation;
        Changed?.Invoke();
        Happened?.Invoke(new OperationEvent(operation, null));
        return new RunningOperation(operation, outcome =>
        {
            if (!_running.TryRemove(operation.Id, out _))
                return;
            Changed?.Invoke();
            Happened?.Invoke(new OperationEvent(operation, outcome));
        });
    }

    /// <summary>All that run now, the most recent first.</summary>
    public IReadOnlyList<StorageOperation> Running => [.. _running.Values.OrderByDescending(operation => operation.Started)];

    /// <summary>
    /// Those the user may see, the most recent first: admins see all of them, everyone else those in what they may read (a password locks
    /// counts), except those only admins see. Nobody who isn't logged in sees any.
    /// </summary>
    public IReadOnlyList<StorageOperation> VisibleTo(ClaimsPrincipal user, AccessTree tree)
        => [.. Running.Where(operation => MaySee(user, operation, tree))];

    /// <summary>Whether the user may see the operation (also one that ended): as for <see cref="VisibleTo"/>.</summary>
    public bool MaySee(ClaimsPrincipal user, StorageOperation operation, AccessTree tree)
        => user.Identity?.IsAuthenticated == true
           && (user.IsInRole(AppAccess.AdminRole)
               || (!operation.AdminsOnly && tree.GetAccess(user, path.ToPhysicalPath(operation.VirtualPath) ?? operation.PhysicalPath).CanRead));

    public StorageOperation? Find(Guid id) => _running.GetValueOrDefault(id);

    /// <summary>What the list calls it: what it does, and where ("Zipping /docs/vault").</summary>
    public string TitleOf(StorageOperation operation)
        => texts.TitleOf(operation.Kind, VirtualPaths.ToAddress(operation.VirtualPath));

    /// <summary>
    /// The title of the earliest one that runs now and is of the kind (and not <paramref name="except"/>), for what waits for it: null if none
    /// does.
    /// </summary>
    public string? WaitingFor(OperationKind kind, Func<StorageOperation, bool>? except = null)
        => _running.Values.Where(operation => operation.Kind == kind && except?.Invoke(operation) != true).MinBy(operation => operation.Started)
            is { } running ? TitleOf(running) : null;

    /// <summary>Whether the user may stop it: who started it, and admins (only admins one the app started).</summary>
    public static bool MayCancel(ClaimsPrincipal user, StorageOperation operation)
        => user.IsInRole(AppAccess.AdminRole)
           || (operation.UserId is not null && operation.UserId == user.FindFirst(UserClaims.UserId)?.Value);
}
