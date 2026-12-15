using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Components.Archive;

/// <summary>
/// Tells each page the archives being made for its user (the message <see cref="MessageName"/>), for the page that waits for one to download
/// it (_ArchiveModal.ts): <c>[ { id, done, status, leftOutUnreadable, failure, failureStatus } ]</c>, those being made and those
/// that finished within <see cref="FinishedShownFor"/>. Again when one begins or finishes, and while any is being made, how far it got every
/// <see cref="LiveUpdates.ProgressEvery"/>.
/// </summary>
/// <remarks>
/// It also keeps one being made while the page that asked for it is open (<see cref="ArchiveJob.PageId"/>, for a connection of the same
/// user): otherwise it is cancelled once nothing asked about it for <see cref="PreparedArchives.AbandonAfter"/>.
/// </remarks>
public sealed class ArchiveLiveUpdates(PreparedArchives archives, Operations.StorageOperations operations, Auth.AccessTree tree,
    TimeProvider time, LiveConnections connections, PasswordLocks locks, ILogger<ArchiveLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "archives";

    /// <summary>How long one that finished is still told of, for a page that wasn't connected when it finished.</summary>
    public static readonly TimeSpan FinishedShownFor = TimeSpan.FromMinutes(10);

    protected override string Message => MessageName;

    protected override bool IsMoving => archives.AnyRunning;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => archives.JobsChanged += wake, () => archives.JobsChanged -= wake);

    protected override void BeforeTelling(IReadOnlyCollection<LiveConnection> open)
    {
        foreach (ArchiveJob job in archives.Running)
            if (job.PageId is { } page && open.Any(connection => connection.PageId == page && connection.UserId == job.UserId))
                job.Asked();
    }

    protected override object DataFor(LiveConnection connection)
    {
        if (connection.UserId is not { } userId)
            return Array.Empty<object>();
        DateTimeOffset shownSince = Time.GetUtcNow() - FinishedShownFor;
        return archives.JobsOf(userId).Where(job => job.FinishedAt is not { } finished || finished >= shownSince).Select(job =>
        {
            // (Finished without an archive: the refusal it ended with, as GET ?archive=<id>&progress answers it)
            bool done = job.FinishedAt is not null;
            ArchiveJobResult? result = done && job.Finished.IsCompletedSuccessfully ? job.Finished.Result : null;
            bool failed = done && result?.Archive is null;
            return new
            {
                id = job.Id,
                done,
                status = operations.StatusFor(connection.User, job.Work.Status, tree),
                leftOutUnreadable = result?.LeftOutUnreadable ?? false,
                failure = failed ? result?.Failure ?? "" : null,
                failureStatus = failed ? (result?.FailureStatus is > 0 and var status ? status : StatusCodes.Status500InternalServerError) : (int?)null
            };
        }).ToList();
    }
}
