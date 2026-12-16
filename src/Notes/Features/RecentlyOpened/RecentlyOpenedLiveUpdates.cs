using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.RecentlyOpened;

/// <summary>
/// Tells the page of each directory what its user recently opened further down in it: the message <see cref="MessageName"/> with the paths from
/// the directory, the latest first. Where the page shows others, it fetches that part of the listing again (_RecentlyOpened.ts). Every other
/// page gets an empty list.
/// </summary>
public sealed class RecentlyOpenedLiveUpdates(TabSessions sessions, RecentlyOpenedEntries entries, IPathService paths, LiveConnections connections,
    PasswordLocks locks, TimeProvider time, ILogger<RecentlyOpenedLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "recentlyOpened";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => sessions.Changed += wake, () => sessions.Changed -= wake);

    protected override object DataFor(LiveConnection connection)
        => connection is { UserId: { } userId, EntryPath: { } entry } && paths.ToPhysicalPath(entry) is { } directory
            ? entries.Of(connection.User, userId, directory).Select(found => found.Path).ToList()
            : Array.Empty<string>();
}
