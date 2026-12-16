using System.Security.Claims;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Operations;
using Notes.Features.Passwords;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>An archived folder that needs attention, as the pages of a user get it.</summary>
/// <param name="Address">Its address as it is read.</param>
/// <param name="Href">Its address as a link has it.</param>
/// <param name="IsRed">Whether it can't be opened for it.</param>
public sealed record ProblemForPage(string Address, string Href, string Text, bool IsRed);

/// <summary>The archived folders that need attention and that a user may read, for the list of operations and what the pages are told of them.</summary>
public sealed class ProblemsForPages(ProblemsForUsers forUsers, ProblemTexts texts)
{
    public IReadOnlyList<ProblemForPage> VisibleTo(ClaimsPrincipal user)
        => [.. forUsers.VisibleTo(user).Select(found => new ProblemForPage(
            Address: forUsers.AddressOf(found.Folder),
            Href: VirtualPaths.ToAddress(forUsers.VirtualPathOf(found.Folder)),
            Text: texts.Name(found.Problem.Kind),
            IsRed: found.Problem.KeepsItClosed))];
}

/// <summary>
/// Tells each page the archived folders that need attention and that its user may read, for the list of operations and the mark of its button
/// (_Operations.ts): the message <see cref="MessageName"/> with a list of <see cref="ProblemForPage"/>, again whenever one is found or gone.
/// </summary>
public sealed class ProblemLiveUpdates(FolderProblems problems, ProblemsForPages forPages, LiveConnections connections,
    PasswordLocks locks, TimeProvider time, ILogger<ProblemLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "problems";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => problems.Changed += wake, () => problems.Changed -= wake);

    protected override object DataFor(LiveConnection connection)
        => forPages.VisibleTo(connection.User);
}

/// <summary>
/// Tells the pages at a folder, in it or above it when a problem of it is found (the message <see cref="MessageName"/>, a toast in
/// _Operations.ts): <c>{ text, address }</c>. Once, and only those whose user may read the folder. (That zipping failed is told by the toast of
/// the zipping.)
/// </summary>
public sealed class ProblemNotifications(FolderProblems problems, ProblemsForUsers forUsers, ProblemTexts texts, LiveConnections connections,
    PasswordLocks locks, ILogger<ProblemNotifications> logger) : IHostedService
{
    public const string MessageName = "problemFound";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        problems.Found += Tell;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        problems.Found -= Tell;
        return Task.CompletedTask;
    }

    // (From the thread that looked, which may hold the gate of the folder: not held up by telling)
    private void Tell(FolderWithProblem found)
    {
        if (found.Problem.Kind != FolderProblemKind.LastZippingFailed)
            _ = Task.Run(() => TellAsync(found));
    }

    private async Task TellAsync(FolderWithProblem found)
    {
        foreach (LiveConnection connection in connections.Open)
        {
            try
            {
                string folder = forUsers.VirtualPathOf(found.Folder);
                if (connection.EntryPath is not { } entry || !OperationNotifications.IsAtInsideOrAbove(entry, folder))
                    continue;
                using (locks.WithUnlocks(connection.Unlocks))
                    if (!forUsers.MayRead(connection.User, found.Folder))
                        continue;
                await connections.SendAsync(connection, MessageName, new
                {
                    text = texts.Found(forUsers.AddressOf(found.Folder), found.Problem.Kind),
                    address = VirtualPaths.ToAddress(folder)
                }, CancellationToken.None);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Could not tell a page that {folder} needs attention", found.Folder);
            }
        }
    }
}
