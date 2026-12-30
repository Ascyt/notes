using Notes.Features.Auth;
using Notes.Features.Components.OwnFileChoices;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Operations;
using Notes.Features.Passwords;

namespace Notes.Features.Components.Upload;

/// <summary>
/// Tells each page the uploaded archives being unzipped, and those that were lately (the message <see cref="MessageName"/>), for their bars
/// in the listing (_UnzipMark.ts): <c>[ { directory, name, state: "unzipping" | "unzipped" | "failed", status, folder, leftOut,
/// ownFilesLeftOut, error } ]</c>. Again when one begins or ends, and while any is, how far they got every
/// <see cref="LiveUpdates.ProgressEvery"/>.
/// </summary>
/// <remarks>Only those in a directory the user may read, where they may read the archive (while it is there).</remarks>
public sealed class UploadUnzipLiveUpdates(UploadedArchiveUnzipper unzipper, StorageOperations operations, IPathService paths,
    AccessTree tree, LiveConnections connections, PasswordLocks locks, TimeProvider time, OwnFileTexts ownFileTexts,
    ILogger<UploadUnzipLiveUpdates> logger)
    : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "uploadUnzips";

    protected override string Message => MessageName;

    protected override bool IsMoving => unzipper.AnyRunning;

    // (Each is a storage operation, which ends once how it ended is remembered)
    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => operations.Changed += wake, () => operations.Changed -= wake);

    protected override object DataFor(LiveConnection connection)
        => unzipper.Recent().Where(unzipping => MayRead(connection, unzipping.PhysicalPath)).Select(unzipping => new
        {
            directory = VirtualPaths.ToAddress(paths.ToVirtualPath(Path.GetDirectoryName(unzipping.PhysicalPath)!) is var shown and not "."
                ? shown.Replace('\\', '/') : ""),
            name = Path.GetFileName(unzipping.PhysicalPath),
            state = unzipping.Outcome is null ? "unzipping" : unzipping.Outcome.Error is null ? "unzipped" : "failed",
            status = unzipping.Status is { } status ? operations.StatusFor(connection.User, status, tree) : null,
            folder = unzipping.Outcome?.FolderVirtualPath,
            leftOut = unzipping.Outcome?.LeftOut ?? 0,
            ownFilesLeftOut = unzipping.Outcome is { } outcome ? Shown(outcome.OwnFilesLeftOut) : [],
            error = unzipping.Outcome?.Error
        }).ToList();

    /// <summary>The first few of the messages: each becomes one on the page.</summary>
    private IReadOnlyList<string> Shown(IReadOnlyList<string> messages)
        => messages.Count <= MaxMessages ? messages : [.. messages.Take(MaxMessages), ownFileTexts.AndMore(messages.Count - MaxMessages)];

    private const int MaxMessages = 4;

    private bool MayRead(LiveConnection connection, string archive)
        => tree.CanOpen(connection.User, Path.GetDirectoryName(archive)!)
           && (!File.Exists(archive) || tree.GetAccess(connection.User, archive).CanRead);
}
