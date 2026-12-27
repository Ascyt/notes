using System.Collections.Concurrent;
using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Operations.Switching;

namespace Notes.Features.Operations;

/// <summary>
/// A <see cref="StorageOperation"/> from <see cref="StorageOperations.Begin"/> until it is disposed, which ends it. How it ended is said with
/// <see cref="EndAs(OperationEnd)"/> first; without it, it ended <see cref="OperationOutcome.Done"/> (or <see cref="OperationOutcome.Stopped"/>,
/// if it was told to stop).
/// </summary>
public sealed class RunningOperation : IDisposable
{
    private readonly Action _announce;
    private readonly Action<OperationEnd> _end;
    private OperationEnd? _endedAs;
    private int _ended;

    internal RunningOperation(StorageOperation operation, Action announce, Action<OperationEnd> end)
    {
        Operation = operation;
        _announce = announce;
        _end = end;
    }

    public StorageOperation Operation { get; }

    /// <summary>
    /// Its work begins now, which is told (once): for one that was begun without being announced, as it wasn't known yet whether there is
    /// anything to do. One that ends without this isn't told of at all. For a part of another operation, that one is announced.
    /// </summary>
    public void Announce() => _announce();

    /// <summary>How it ended, said before it is disposed.</summary>
    public void EndAs(OperationEnd end) => _endedAs = end;

    public void EndAs(OperationOutcome outcome) => EndAs(new OperationEnd(outcome));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0)
            return;
        OperationEnd end = _endedAs ?? new OperationEnd(Operation.IsCancelled ? OperationOutcome.Stopped : OperationOutcome.Done);
        _end(end.Outcome == OperationOutcome.Stopped && Operation.Work.IsStoppedBySwitch ? end with { Reason = OperationReason.SwitchedOff }
            : end.Outcome == OperationOutcome.Stopped && Operation.IsCancelled
            ? end with { Reason = OperationReason.Cancelled, CancelledById = Operation.CancelledById, CancelledByName = Operation.CancelledByName }
            : end);
    }
}

/// <summary>
/// Work on the storage that is running now (for the list of <see cref="OperationsLiveUpdates"/>): what it is, where (a physical path, whose readers
/// may see it), who started it (null: the app itself), how far it got and what it is doing, and how to stop it.
/// </summary>
public sealed class StorageOperation
{
    private readonly Action<StorageOperation> _cancelled;
    private int _isCancelled;
    private int _announced;

    internal StorageOperation(Guid id, OperationKind kind, string physicalPath, string virtualPath, ClaimsPrincipal? user, DateTimeOffset started,
        WorkProgress work, bool adminsOnly, Action<StorageOperation> cancelled, IReadOnlyList<string> alsoAt, OperationContext? context,
        Func<bool>? isNeededElsewhere)
    {
        Id = id;
        PartOf = context?.PartOf;
        Batch = context?.Batch;
        Kind = kind;
        AlsoAt = alsoAt;
        AdminsOnly = adminsOnly;
        PhysicalPath = physicalPath;
        VirtualPath = virtualPath;
        IsOfFile = File.Exists(physicalPath);
        // (Part of something someone asked for: theirs, also once the request that asked for it was answered)
        UserId = context is null ? UserClaims.IdOf(user) : PartOf?.UserId ?? Batch?.UserId;
        UserName = context is null ? UserClaims.NameOf(user) : PartOf?.UserName ?? Batch?.UserName;
        Started = started;
        Work = work;
        IsNeededElsewhere = isNeededElsewhere;
        _cancelled = cancelled;
    }

    public Guid Id { get; }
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

    /// <summary>The entries it works on, which can't be changed meanwhile: marked in the listings (_EntriesInWork.ts).</summary>
    public IReadOnlyList<OperationEntry> Entries { get; init; } = [];

    /// <summary>Whether the request that asked for it was answered before it ended.</summary>
    internal EarlyAnswer EarlyAnswer { get; } = new();

    /// <summary>The operation it is a part of (the zipping that a move needs), if any: under which the list shows it.</summary>
    public StorageOperation? PartOf { get; }

    /// <summary>Those it is done with in one go, if any.</summary>
    public OperationBatch? Batch { get; }

    /// <summary>
    /// Where what it worked on is now (physical), if it isn't where it was (a rename): who may see that may see that this ended. (Where it was,
    /// nothing says any more who may know of it.)
    /// </summary>
    public string? MovedTo { get; set; }

    /// <summary>Whether it is of a file (an uploaded archive), not a directory.</summary>
    public bool IsOfFile { get; }

    /// <summary>Who started it; null if the app did (zipping idle folders, going on after a restart).</summary>
    public string? UserId { get; }

    public string? UserName { get; }
    public DateTimeOffset Started { get; }

    /// <summary>How far it got, what it does now, and what stops it.</summary>
    public WorkProgress Work { get; }

    /// <summary>Whether something else waits for it too, besides what it is a part of: it goes on then when that is cancelled.</summary>
    internal Func<bool>? IsNeededElsewhere { get; }

    /// <summary>Whether someone cancelled it (it may take a moment to stop).</summary>
    public bool IsCancelled => Volatile.Read(ref _isCancelled) != 0;

    /// <summary>Who told it to stop, if someone did.</summary>
    public string? CancelledById { get; private set; }

    public string? CancelledByName { get; private set; }

    /// <summary>Whether it was told that it began.</summary>
    internal bool IsAnnounced => Volatile.Read(ref _announced) != 0;

    /// <summary>Whether it is to be told now that it began: only the first time.</summary>
    internal bool MarkAnnounced() => Interlocked.Exchange(ref _announced, 1) == 0;

    /// <summary>Stops it, and what is done for it, as soon as it safely can. False if it is past the point where it can: it finishes.</summary>
    /// <param name="bySwitch">See <see cref="WorkProgress.IsStoppedBySwitch"/>.</param>
    public bool Cancel(ClaimsPrincipal? by = null, bool bySwitch = false)
    {
        if (Interlocked.Exchange(ref _isCancelled, 1) != 0)
            return true;
        // (Said first: it may have ended by the time cancelling returns)
        (CancelledById, CancelledByName) = (UserClaims.IdOf(by), UserClaims.NameOf(by));
        if (!Work.TryCancel(bySwitch))
        {
            Volatile.Write(ref _isCancelled, 0);
            return false;
        }
        _cancelled(this);
        return true;
    }
}

/// <summary>
/// The <see cref="StorageOperation"/>s running now, in memory. Each long piece of work registers itself (<see cref="Begin"/>) for as long as it
/// runs. Who started it is the user of the request it starts in, if any. While they are switched off (<see cref="StorageOperationsSwitch"/>),
/// what runs is cancelled, and what begins is cancelled before it does anything.
/// </summary>
public sealed class StorageOperations
{
    private readonly ConcurrentDictionary<Guid, StorageOperation> _running = new();
    private readonly IHttpContextAccessor _accessor;
    private readonly TimeProvider _time;
    private readonly IPathService _path;
    private readonly OperationTexts _texts;
    private readonly StorageOperationsSwitch _storageSwitch;
    private readonly ILogger<StorageOperations> _logger;

    public StorageOperations(IHttpContextAccessor accessor, TimeProvider time, IPathService path, OperationTexts texts,
        StorageOperationsSwitch storageSwitch, ILogger<StorageOperations> logger)
    {
        (_accessor, _time, _path, _texts, _storageSwitch, _logger) = (accessor, time, path, texts, storageSwitch, logger);
        storageSwitch.SwitchedOff += StopAll;
    }

    /// <summary>
    /// Whether any may begin. What a user asks for is refused with <see cref="WhyNoneMayBegin"/> before it takes or changes anything; what
    /// the app does by itself is left for later.
    /// </summary>
    public bool AreSwitchedOn => _storageSwitch.IsOn;

    /// <summary>What a user who asks for one is told while they are switched off (409); null while they are on.</summary>
    public string? WhyNoneMayBegin => AreSwitchedOn ? null : _texts.SwitchedOff;

    /// <summary>They were switched off: everything that runs is cancelled. What is past the point where it can be finishes, with its parts.</summary>
    private void StopAll()
    {
        // (What others are a part of first: a part goes on if that finishes)
        foreach (StorageOperation operation in _running.Values.OrderBy(operation => operation.PartOf is null ? 0 : 1).ToList())
        {
            try
            {
                if (operation.PartOf is null || OutermostOf(operation).IsCancelled)
                    _ = operation.Cancel(bySwitch: true);
            }
            catch (Exception e)
            {
                // (The others are stopped all the same)
                _logger.LogError(e, "Could not stop the storage operation {title}", TitleOf(operation));
            }
        }
    }

    /// <summary>One began, ended or was told to stop (how far one got changes all the time, and says nothing here).</summary>
    public event Action? Changed;

    /// <summary>One, or several together, began or ended (with how), after <see cref="Changed"/>: what is told in toasts.</summary>
    public event Action<OperationAnnouncement>? Announced;

    /// <summary>
    /// Registers work that runs from now until the result is disposed. <paramref name="user"/> is who started it; by default the user of the
    /// request this is called in (none outside of one: the app).
    /// </summary>
    /// <param name="work">How far it got, and what stops it: the caller's, which says in it what it does.</param>
    /// <param name="adminsOnly">See <see cref="StorageOperation.AdminsOnly"/>.</param>
    /// <param name="alsoAt">See <see cref="StorageOperation.AlsoAt"/>.</param>
    /// <param name="context">What it is done for, if it isn't asked for on its own.</param>
    /// <param name="announced">
    /// Whether it is told at once that it began; otherwise with <see cref="RunningOperation.Announce"/>, once there is something to do.
    /// </param>
    /// <param name="id">Its id, if it has one already: what the page that waits for it knows it by (<see cref="IdNamedBy"/>).</param>
    /// <param name="isNeededElsewhere">See <see cref="StorageOperation.IsNeededElsewhere"/>.</param>
    /// <param name="entries">See <see cref="StorageOperation.Entries"/>.</param>
    public RunningOperation Begin(OperationKind kind, string physicalPath, WorkProgress work, ClaimsPrincipal? user = null,
        bool adminsOnly = false, IReadOnlyList<string>? alsoAt = null, OperationContext? context = null, bool announced = true,
        Guid? id = null, Func<bool>? isNeededElsewhere = null, IReadOnlyList<OperationEntry>? entries = null)
    {
        StorageOperation Create(Guid itsId) => new(itsId, kind, physicalPath, VirtualPathOf(physicalPath), Starter(user), _time.GetUtcNow(), work,
            adminsOnly, CancelParts, [.. (alsoAt ?? []).Select(other => other.Trim('/'))], context, isNeededElsewhere)
            { Entries = entries ?? [] };

        StorageOperation operation = Create(id ?? Guid.NewGuid());
        // (A page names each with a new id; one that names one that is taken gets another)
        if (!_running.TryAdd(operation.Id, operation))
        {
            operation = Create(Guid.NewGuid());
            _running[operation.Id] = operation;
        }
        work.OperationId = operation.Id;
        // Its request was answered before it even began. (Asked once it can be found: either this sees the answer, or the answer sees it)
        if (context is null && _askedForBy.Value is { User: not null } asking && asking.IsAnswered())
            _ = operation.EarlyAnswer.TryGive();
        // What it is a part of was cancelled just before this was there to be cancelled with it
        if (operation.PartOf is { IsCancelled: true } cancelled)
            _ = operation.Cancel(bySwitch: cancelled.Work.IsStoppedBySwitch);
        // (Asked once it is in the list, so that one that begins just as they are switched off is stopped here or by StopAll. A part of one that
        // finishes goes on with it.)
        else if (operation.PartOf is null && !AreSwitchedOn)
            _ = operation.Cancel(bySwitch: true);
        Changed?.Invoke();
        if (announced)
            Announce(operation);
        return new RunningOperation(operation, () => Announce(operation), end =>
        {
            if (!_running.TryRemove(operation.Id, out _))
                return;
            bool isAnsweredAlready = operation.EarlyAnswer.EndWork();
            Changed?.Invoke();
            if (operation.PartOf is null)
                operation.Batch?.Ended(operation.VirtualPath, end);
            if (operation.IsAnnounced)
                Announced?.Invoke(AnnouncementOf(operation, end) with { IsAnsweredAlready = isAnsweredAlready });
        });
    }

    /// <summary>One was cancelled: what is done for it stops with it.</summary>
    private void CancelParts(StorageOperation operation)
    {
        foreach (StorageOperation part in _running.Values.Where(other => other.PartOf?.Id == operation.Id))
            if (part.IsNeededElsewhere?.Invoke() != true)
                _ = part.Cancel(bySwitch: operation.Work.IsStoppedBySwitch);
        Changed?.Invoke();
    }

    /// <summary>
    /// The header with which a page names the operation that its request starts, by a new id (a UUID): to show how far it got, and cancel it,
    /// while it waits for the answer.
    /// </summary>
    public const string IdHeader = "X-Notes-Operation";

    /// <summary>The id the request names its operation by (<see cref="IdHeader"/>), or null.</summary>
    public static Guid? IdNamedBy(HttpRequest request)
        => Guid.TryParse(request.Headers[IdHeader].ToString(), out Guid id) ? id : null;

    /// <summary>
    /// Several operations of the kind that are done in one go, told together (see <see cref="OperationBatch"/>): each is begun with this as its
    /// <see cref="OperationContext.Batch"/>. Who started them is the user of the request this is called in, if any.
    /// </summary>
    public OperationBatch BeginBatch(OperationKind kind, IEnumerable<BatchItem> items)
    {
        ClaimsPrincipal? user = Starter(null);
        Func<bool>? isAnswered = _askedForBy.Value?.IsAnswered;
        return new OperationBatch(kind, items, VirtualPathOf, UserClaims.IdOf(user), UserClaims.NameOf(user),
            announcement => Announced?.Invoke(announcement with { IsAnsweredAlready = announcement.HasEnded && isAnswered?.Invoke() == true }));
    }

    /// <summary>
    /// Whether what is begun now is asked for by a user (it is called in a request): in the list at once, also while it waits. Otherwise the app
    /// does it by itself, and begins it once nothing keeps it from being done (docs/development/storage-operations.md, When an operation begins).
    /// </summary>
    public bool IsAskedFor => _askedForBy.Value?.User is not null || _accessor.HttpContext is not null;

    /// <summary>
    /// Until the result is disposed, what this flow begins is asked for by the user, also once the request that started it is over
    /// (<see cref="OngoingWork"/>). Not what still runs then in flows it started: that is the app's, as after a request.
    /// </summary>
    /// <param name="isAnswered">Whether the request was answered before that ended.</param>
    internal IDisposable AskedForBy(ClaimsPrincipal user, Func<bool> isAnswered)
    {
        Asking asking = new() { User = user, IsAnswered = isAnswered };
        _askedForBy.Value = asking;
        return asking;
    }

    private readonly AsyncLocal<Asking?> _askedForBy = new();

    private sealed class Asking : IDisposable
    {
        public ClaimsPrincipal? User { get; set; }

        public required Func<bool> IsAnswered { get; init; }

        public void Dispose() => User = null;
    }

    /// <summary>
    /// Its request is answered now, and it goes on without that: who started it is told that it began and how it ended. False if it ended already.
    /// </summary>
    internal bool TryGoOnAlone(StorageOperation operation)
    {
        if (!operation.EarlyAnswer.TryGive())
            return false;
        Announce(operation);
        return true;
    }

    /// <summary>Who starts something: the user given, or that of the request this is called in; null for nobody who is logged in (the app).</summary>
    private ClaimsPrincipal? Starter(ClaimsPrincipal? user)
        => (user ?? _askedForBy.Value?.User ?? _accessor.HttpContext?.User) is { Identity.IsAuthenticated: true } starter ? starter : null;

    private string VirtualPathOf(string physicalPath)
        => _path.ToVirtualPath(physicalPath) is var shown and not "." ? shown : "";

    private void Announce(StorageOperation operation)
    {
        // (Stopped before it did anything)
        if (operation.Work.IsStoppedBySwitch)
            return;
        // A part of something else tells that that began; one of several is told with them
        if (operation.PartOf is { } outer)
            Announce(outer);
        else if (operation.Batch is null && operation.MarkAnnounced())
            Announced?.Invoke(AnnouncementOf(operation, end: null));
    }

    private OperationAnnouncement AnnouncementOf(StorageOperation operation, OperationEnd? end)
    {
        // (One that moved is told where it is now too: the page of who renamed it is there by then)
        AnnouncedOperation announced = operation.MovedTo is { } now
            ? new(operation.Kind, operation.VirtualPath, now, [.. operation.AlsoAt, VirtualPathOf(now)], operation.AdminsOnly, end) { HasMoved = true }
            : new(operation.Kind, operation.VirtualPath, operation.PhysicalPath, operation.AlsoAt, operation.AdminsOnly, end);
        return new OperationAnnouncement(operation.Id, [announced], operation.UserId, operation.UserName, HasEnded: end is not null);
    }

    /// <summary>All that run now, the most recent first.</summary>
    public IReadOnlyList<StorageOperation> Running => [.. _running.Values.OrderByDescending(operation => operation.Started)];

    /// <summary>
    /// Those the user may see, the most recent first: admins see all of them, everyone else those in what they may read (a password locks
    /// counts), except those only admins see. Nobody who isn't logged in sees any.
    /// </summary>
    public IReadOnlyList<StorageOperation> VisibleTo(ClaimsPrincipal user, AccessTree tree)
        => [.. Running.Where(operation => MaySee(user, operation, tree))];

    private bool MaySee(ClaimsPrincipal user, StorageOperation operation, AccessTree tree)
        => MaySee(user, operation.AdminsOnly, operation.MovedTo ?? _path.ToPhysicalPath(operation.VirtualPath) ?? operation.PhysicalPath, tree);

    /// <summary>Whether the user may see the operation (also one that ended): as for <see cref="VisibleTo"/>.</summary>
    public bool MaySee(ClaimsPrincipal user, AnnouncedOperation operation, AccessTree tree)
        => MaySee(user, operation.AdminsOnly,
            operation.HasMoved ? operation.PhysicalPath : _path.ToPhysicalPath(operation.VirtualPath) ?? operation.PhysicalPath, tree);

    private static bool MaySee(ClaimsPrincipal user, bool adminsOnly, string physicalPath, AccessTree tree)
        => user.Identity?.IsAuthenticated == true
           && (user.IsInRole(AppAccess.AdminRole) || (!adminsOnly && tree.CanOpen(user, physicalPath)));

    public StorageOperation? Find(Guid id) => _running.GetValueOrDefault(id);

    /// <summary>What the list calls it: what it does, and where ("Zipping /docs/vault").</summary>
    public string TitleOf(StorageOperation operation)
        => _texts.TitleOf(operation.Kind, VirtualPaths.ToAddress(operation.VirtualPath));

    /// <summary>
    /// The id of the earliest one that runs now and is of the kind (and not <paramref name="except"/>), for what waits for it: null if none does.
    /// </summary>
    public Guid? EarliestOf(OperationKind kind, Func<StorageOperation, bool>? except = null)
        => _running.Values.Where(operation => operation.Kind == kind && except?.Invoke(operation) != true).MinBy(operation => operation.Started)?.Id;

    /// <summary>
    /// The status as the user is told it: with the title of the operation it waits for, if that still runs and they may see it (it says where
    /// that works).
    /// </summary>
    public WorkStatus StatusFor(ClaimsPrincipal user, WorkStatus status, AccessTree tree)
        => TitleFor(user, status.WaitsForId, tree) is { } other ? status with { WaitingFor = other } : status;

    /// <summary>What the operation is called for the user, if it still runs and they may see it (it says where that works); null otherwise.</summary>
    public string? TitleFor(ClaimsPrincipal user, Guid? id, AccessTree tree)
        => id is { } known && Find(known) is { } operation && MaySee(user, operation, tree) ? TitleOf(operation) : null;

    /// <summary>What it is a part of, if it is one: that is what is cancelled, as it can't go on without it.</summary>
    public static StorageOperation OutermostOf(StorageOperation operation)
        => operation.PartOf is { } outer ? OutermostOf(outer) : operation;

    /// <summary>Whether the user may stop it: who started it, and admins (only admins one the app started).</summary>
    public static bool MayCancel(ClaimsPrincipal user, StorageOperation operation)
        => user.IsInRole(AppAccess.AdminRole)
           || (operation.UserId is not null && operation.UserId == user.FindFirst(UserClaims.UserId)?.Value);
}
