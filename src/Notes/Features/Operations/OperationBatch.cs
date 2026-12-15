using System.Collections.Concurrent;

namespace Notes.Features.Operations;

/// <summary>A folder of an <see cref="OperationBatch"/>.</summary>
/// <param name="FailedBefore">Why it failed the last time, if this is another try at it: the same failure isn't told again.</param>
public sealed record BatchItem(string PhysicalPath, OperationReason? FailedBefore = null);

/// <summary>
/// Several operations of one kind that are done in one go (the idle folders, the archive button): told together, once that they begin and, when
/// this is disposed, once how they ended, instead of two toasts for each. Each is in the list of operations on its own.
/// </summary>
public sealed class OperationBatch : IDisposable
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly OperationKind _kind;
    private readonly List<(BatchItem Item, string VirtualPath)> _items;
    private readonly Func<string, string> _virtualPathOf;
    private readonly Action<OperationAnnouncement> _announce;
    private readonly ConcurrentDictionary<string, OperationEnd> _ends = new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    internal OperationBatch(OperationKind kind, IEnumerable<BatchItem> items, Func<string, string> virtualPathOf, string? userId, string? userName,
        Action<OperationAnnouncement> announce)
    {
        (_kind, _virtualPathOf, _announce, UserId, UserName) = (kind, virtualPathOf, announce, userId, userName);
        _items = [.. items.Select(item => (item, virtualPathOf(item.PhysicalPath)))];
        // (Another try at one that failed is only told if it ends another way)
        Announce([.. _items.Where(item => item.Item.FailedBefore is null).Select(item => Announced(item.Item, item.VirtualPath, null))],
            hasEnded: false);
    }

    /// <summary>Who started them all; null for the app. (The work may go on after the request that asked for it.)</summary>
    public string? UserId { get; }

    public string? UserName { get; }

    internal void Ended(string virtualPath, OperationEnd end) => _ends[virtualPath] = end;

    /// <summary>
    /// How the folder (physical) came out where no operation of this did it: someone else was at it already, or it couldn't be begun with.
    /// Without effect if one of its operations ended.
    /// </summary>
    public void EndedElsewhere(string physicalPath, OperationEnd end) => _ends.TryAdd(_virtualPathOf(physicalPath), end);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        List<AnnouncedOperation> ended = [];
        foreach ((BatchItem item, string virtualPath) in _items)
        {
            // (One without an end never came to be worked on: another one failed before it)
            OperationEnd end = _ends.GetValueOrDefault(virtualPath) ?? new OperationEnd(OperationOutcome.Stopped);
            bool isKnown = item.FailedBefore is { } before && (end.Outcome == OperationOutcome.Stopped || end.Reason == before && !end.IsDone);
            if (!isKnown)
                ended.Add(Announced(item, virtualPath, end));
        }
        Announce(ended, hasEnded: true);
    }

    private AnnouncedOperation Announced(BatchItem item, string virtualPath, OperationEnd? end)
        => new(_kind, virtualPath, item.PhysicalPath, [], AdminsOnly: false, end);

    private void Announce(IReadOnlyList<AnnouncedOperation> operations, bool hasEnded)
    {
        if (operations.Count > 0)
            _announce(new OperationAnnouncement(_id, operations, UserId, UserName, hasEnded));
    }
}
