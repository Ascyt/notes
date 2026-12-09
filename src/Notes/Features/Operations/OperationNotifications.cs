using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Operations;

/// <summary>
/// Tells the pages of an entry when a storage operation begins or ends there (the message <see cref="MessageName"/>, a toast in
/// _Operations.ts): <c>{ id, outcome: null | "done" | "stopped" | "failed", text }</c>, null when it began. "There" is where the page is
/// (<see cref="LiveConnection.EntryPath"/>): at the entry, inside it, or in a folder above it (what it works on, see
/// <see cref="StorageOperation.AlsoAt"/>, counts too), as all of that changes what the page shows. Only pages whose user may see the
/// operation (<see cref="StorageOperations.MaySee"/>), the pages of whoever started it too.
/// </summary>
public sealed class OperationNotifications(StorageOperations operations, LiveConnections connections, AccessTree tree, PasswordLocks locks,
    OperationTexts texts, ILogger<OperationNotifications> logger) : IHostedService
{
    public const string MessageName = "operationEvent";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        operations.Happened += Tell;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        operations.Happened -= Tell;
        return Task.CompletedTask;
    }

    // (From the thread of the work, which isn't held up by telling)
    private void Tell(OperationEvent happened) => _ = Task.Run(() => TellAsync(happened));

    private async Task TellAsync(OperationEvent happened)
    {
        StorageOperation operation = happened.Operation;
        string[] where = [operation.VirtualPath, .. operation.AlsoAt];
        foreach (LiveConnection connection in connections.Open)
        {
            try
            {
                if (connection.EntryPath is not { } entry || !where.Any(path => IsAtInsideOrAbove(entry, path)))
                    continue;
                using (locks.WithUnlocks(connection.Unlocks))
                    if (!operations.MaySee(connection.User, operation, tree))
                        continue;

                await connections.SendAsync(connection, MessageName, new
                {
                    id = operation.Id,
                    outcome = happened.Outcome switch
                    {
                        null => null,
                        OperationOutcome.Done => "done",
                        OperationOutcome.Stopped => "stopped",
                        _ => "failed"
                    },
                    text = TextFor(connection, happened)
                }, CancellationToken.None);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Could not tell a page that an operation began or ended");
            }
        }
    }

    private string TextFor(LiveConnection connection, OperationEvent happened)
    {
        StorageOperation operation = happened.Operation;
        string title = operations.TitleOf(operation);
        if (happened.Outcome is { } outcome)
            return texts.Ended(title, outcome);
        bool isOwn = operation.UserId is not null && operation.UserId == connection.UserId;
        return texts.Began(title, isOwn ? null : operation.UserName ?? texts.TheApp);
    }

    /// <summary>
    /// Whether the entry a page has open is the operation's path, inside it, or above it (both virtual paths, without slashes at either end).
    /// Compared ignoring case, as the paths of the notes are.
    /// </summary>
    public static bool IsAtInsideOrAbove(string entry, string operationPath)
        => entry.Length == 0 || operationPath.Length == 0
           || string.Equals(entry, operationPath, StringComparison.OrdinalIgnoreCase)
           || entry.StartsWith(operationPath + "/", StringComparison.OrdinalIgnoreCase)
           || operationPath.StartsWith(entry + "/", StringComparison.OrdinalIgnoreCase);
}
