using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Editor.Live;

/// <summary>
/// Tells each page of a file who edits it live (the message <see cref="MessageName"/>), for the card of the others and the cursors
/// (FileView.ts): <c>[ { page, userId, name } ]</c>, every page that edits it, the page itself too (it leaves itself out). Again whenever a page
/// starts or stops editing it; every page that isn't one of a file edited live gets an empty list.
/// </summary>
/// <remarks>Only to a page whose user may read the file (the page names it, which is only its word).</remarks>
public sealed class DocumentEditorsLiveUpdates(LiveDocuments documents, IPathService paths, AccessTree tree, LiveConnections connections,
    PasswordLocks locks, TimeProvider time, ILogger<DocumentEditorsLiveUpdates> logger)
    : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "documentEditors";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    protected override IDisposable ListenToChanges(Action wake)
        => Listening(() => documents.EditorsChanged += wake, () => documents.EditorsChanged -= wake);

    protected override object DataFor(LiveConnection connection)
    {
        if (connection.EntryPath is not { } entry || paths.ToPhysicalPath(entry) is not { } physicalPath)
            return Array.Empty<object>();
        IReadOnlyList<DocumentEditor> editors = documents.EditorsOf(physicalPath);
        if (editors.Count == 0 || !tree.GetAccess(connection.User, physicalPath).CanRead)
            return Array.Empty<object>();
        return editors.Select(editor => new { page = editor.Page, userId = editor.UserId, name = editor.Name }).ToList();
    }
}
