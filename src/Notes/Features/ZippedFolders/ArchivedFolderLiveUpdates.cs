using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Operations;
using Notes.Features.Passwords;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Tells each page the archived folders being unzipped or zipped now (the message <see cref="MessageName"/>), for what waits for one to be
/// unzipped and for the bars of the listing (_Unzipping.ts): <c>[ { address, state: "unzipping" | "zipping", progress, status } ]</c>. Again
/// when one begins or ends, and while any is, how far they got every <see cref="LiveUpdates.ProgressEvery"/>. How one ended isn't told: the
/// page asks once (<c>?unzip</c>, <c>?zipping</c>) when it is no longer in the list.
/// </summary>
/// <remarks>
/// Only those the user may read, as the listing marks them (whether one is unzipped tells whether someone used it lately), also while a
/// password locks them.
/// </remarks>
public sealed class ArchivedFolderLiveUpdates(StorageOperations operations, IPathService paths, AccessTree tree, LiveConnections connections,
    PasswordLocks locks, TimeProvider time, ILogger<ArchivedFolderLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "archivedFolders";

    private readonly PasswordLocks _locks = locks;

    protected override string Message => MessageName;

    protected override bool IsMoving => FolderWork().Any();

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => operations.Changed += wake, () => operations.Changed -= wake);

    /// <summary>The unzippings and zippings that run (they are storage operations, by the virtual path of the folder).</summary>
    private IEnumerable<StorageOperation> FolderWork()
        => operations.Running.Where(operation => operation.Kind is OperationKind.Unzipping or OperationKind.Zipping);

    protected override object DataFor(LiveConnection connection)
    {
        using IDisposable ignoring = _locks.IgnoringLocks();
        // (By where the folder is now: its unzipped copy isn't mounted while it is written)
        return FolderWork().Where(operation => paths.ToPhysicalPath(operation.VirtualPath) is { } physical
                && tree.GetAccess(connection.User, physical).CanRead)
            .Select(operation => new
            {
                address = VirtualPaths.ToAddress(operation.VirtualPath),
                state = operation.Kind == OperationKind.Unzipping ? "unzipping" : "zipping",
                progress = operation.Progress,
                status = operation.Status
            }).ToList();
    }
}
