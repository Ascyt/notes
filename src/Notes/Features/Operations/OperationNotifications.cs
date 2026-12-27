using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Operations;

/// <summary>
/// Tells the pages of an entry when storage operations begin or end there (the message <see cref="MessageName"/>, a toast in
/// _Operations.ts): <c>{ id, outcome: null | "done" | "stopped" | "failed", text, address }</c>, outcome null when it began, address where to
/// go for one that failed. "There" is where the page is (<see cref="LiveConnection.EntryPath"/>): at the entry, inside it, or in a folder
/// above it (what it works on, see <see cref="StorageOperation.AlsoAt"/>, counts too), as all of that changes what the page shows. Only pages
/// whose user may see the operation (<see cref="StorageOperations.MaySee"/>), the pages of whoever started it too. Of several done in one go
/// (<see cref="OperationBatch"/>), each page is told of those that concern it, in one toast. Who started one whose request was answered before
/// it ended is told how it ended on every page (<see cref="OperationAnnouncement.IsAnsweredAlready"/>).
/// </summary>
public sealed class OperationNotifications(StorageOperations operations, LiveConnections connections, AccessTree tree, PasswordLocks locks,
    OperationTexts texts, ILogger<OperationNotifications> logger) : IHostedService
{
    public const string MessageName = "operationEvent";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        operations.Announced += Tell;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        operations.Announced -= Tell;
        return Task.CompletedTask;
    }

    private readonly Lock _gate = new();
    private Task _telling = Task.CompletedTask;

    // From the thread of the work, which isn't held up by telling. One after the other: a short one mustn't end before it began. Not in the flow of
    // the request that did the work: that may end right now, and what is looked up for the pages would be asked of it.
    private void Tell(OperationAnnouncement announcement)
    {
        using AsyncFlowControl ownFlow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
        lock (_gate)
            _telling = _telling.ContinueWith(_ => TellAsync(announcement), CancellationToken.None, TaskContinuationOptions.None,
                TaskScheduler.Default).Unwrap();
    }

    private async Task TellAsync(OperationAnnouncement announcement)
    {
        foreach (LiveConnection connection in connections.Open)
        {
            try
            {
                bool isResultForUser = announcement is { HasEnded: true, IsAnsweredAlready: true, UserId: { } starter } && starter == connection.UserId;
                if (connection.EntryPath is null && !isResultForUser)
                    continue;
                List<AnnouncedOperation> shown;
                using (locks.WithUnlocks(connection.Unlocks))
                    // (Who waits for the result is told it, even if they may no longer see where it was)
                    shown = isResultForUser ? [.. announcement.Operations] : [.. announcement.Operations.Where(operation =>
                        operation.AlsoAt.Prepend(operation.VirtualPath).Any(path => IsAtInsideOrAbove(connection.EntryPath!, path))
                        && operations.MaySee(connection.User, operation, tree))];
                if (shown.Count == 0)
                    continue;

                await connections.SendAsync(connection, MessageName, new
                {
                    id = announcement.Id,
                    outcome = !announcement.HasEnded ? null : OutcomeOf(shown) switch
                    {
                        OperationOutcome.Done => "done",
                        OperationOutcome.Stopped => "stopped",
                        _ => "failed"
                    },
                    text = TextFor(connection, announcement, shown, isResultForUser),
                    address = shown.Where(operation => operation.End?.Outcome == OperationOutcome.Failed).ToList() is [{ } failed]
                        ? VirtualPaths.ToAddress(failed.VirtualPath)
                        : null
                }, CancellationToken.None);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Could not tell a page that an operation began or ended");
            }
        }
    }

    /// <summary>
    /// Tells the user on all their pages what became of what they asked for, where the request was answered before that was known: a toast.
    /// </summary>
    /// <param name="virtualPath">Where it was.</param>
    public async Task TellFailureAsync(string? userId, string text, string virtualPath)
    {
        foreach (LiveConnection connection in connections.Open.Where(connection => userId is not null && connection.UserId == userId))
            await connections.SendAsync(connection, MessageName, new
            {
                id = Guid.NewGuid(),
                outcome = "failed",
                text,
                address = VirtualPaths.ToAddress(virtualPath)
            }, CancellationToken.None);
    }

    /// <summary>Of several: failed if any did, done if any was (and the others only stopped).</summary>
    private static OperationOutcome OutcomeOf(List<AnnouncedOperation> ended)
        => ended.Any(operation => operation.End!.Outcome == OperationOutcome.Failed) ? OperationOutcome.Failed
            : ended.Any(operation => operation.End!.IsDone) ? OperationOutcome.Done : OperationOutcome.Stopped;

    private string TextFor(LiveConnection connection, OperationAnnouncement announcement, List<AnnouncedOperation> shown,
        bool isResultForUser)
    {
        string title = shown is [{ } only]
            ? texts.TitleOf(only.Kind, VirtualPaths.ToAddress(only.VirtualPath))
            : texts.TitleOfMany(shown[0].Kind, shown.Count);
        if (!announcement.HasEnded)
            return texts.Began(title, announcement.UserId is not null && announcement.UserId == connection.UserId
                ? null
                : announcement.UserName ?? texts.TheApp);
        if (shown is not [{ End: { } end }])
            return texts.ManyEnded(title, [.. shown.Select(operation => operation.End!)]);
        string ended = texts.Ended(title, end, isCancelledByReader: end.CancelledById is not null && end.CancelledById == connection.UserId,
            isForAdmin: connection.User.IsInRole(AppAccess.AdminRole));
        return isResultForUser ? texts.EndedAfterAnswer(title, ended, end) : ended;
    }

    /// <summary>
    /// Whether the entry a page has open is the operation's path, inside it, or above it (both virtual paths, without slashes at either end).
    /// Compared ignoring case, as the paths of the app are.
    /// </summary>
    public static bool IsAtInsideOrAbove(string entry, string operationPath)
        => entry.Length == 0 || operationPath.Length == 0
           || string.Equals(entry, operationPath, StringComparison.OrdinalIgnoreCase)
           || entry.StartsWith(operationPath + "/", StringComparison.OrdinalIgnoreCase)
           || operationPath.StartsWith(entry + "/", StringComparison.OrdinalIgnoreCase);
}
