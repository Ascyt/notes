using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Live;
using Notes.Features.Live.Tabs;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Editor.Live;

/// <summary>
/// Text files that pages edit live, with auto-save (docs/development/live-connection.md, "Editing live"): each page sends its changes as it makes
/// them, over its live connection (<see cref="LiveHub"/>), and gets everyone's (its own too, which confirms them) in the order they were
/// applied. A change made on an older text than the server's is brought up to date first (<see cref="TextOperation.Transform"/>), as the page
/// does with what it gets. The text is kept in memory while pages edit it and written a moment after the last change (<see cref="WriteAfter"/>,
/// at least every <see cref="WriteAtLeastEvery"/>), and when the last page leaves.
/// </summary>
/// <remarks>
/// A page's changes are numbered (seq), so that one sent again after the connection was lost is applied only once; and the page names the
/// version it last got, so that it is told what it missed when it joins again. Each change carries the hash of the text it made
/// (<see cref="TextHash"/>), which the page compares its own with, and loads the whole text again on a mismatch.
/// A file changed outside the app meanwhile (found before each write, and when a page joins, loads or saves it) wins: the document's text is
/// kept in the app's temporary files if it had changes that weren't written (<see cref="KeptKind"/>), and the pages join again, which gives
/// them the file as it is now with their own changes that weren't confirmed yet.
/// </remarks>
public sealed partial class LiveDocuments(LiveConnections connections, IPathService paths, AccessTree tree, PasswordLocks locks,
    FolderUses folderUses, FileContentsWriter writer, EntryLocations locations, OpenTabs openTabs, Config config, EditorTexts texts,
    TimeProvider time, ILogger<LiveDocuments> logger)
    : IHostedService
{
    /// <summary>A change of a document, to its pages (see <see cref="LiveEdit.ToMessage"/>).</summary>
    public const string EditMessage = "documentEdit";

    /// <summary>The document can no longer be edited (its file is gone, or may no longer be written): <c>{ text }</c>.</summary>
    public const string ClosedMessage = "documentClosed";

    /// <summary>
    /// The document was let go of (its file was changed outside the app): the page joins again, for the file as it is now, and shows
    /// <c>{ text }</c>.
    /// </summary>
    public const string RejoinMessage = "documentRejoin";

    /// <summary>The kind of temporary files (<see cref="EntryLocations.TempDirectoryFor"/>) where the text of such a document is kept.</summary>
    public const string KeptKind = "live-kept";

    /// <summary>Where another page's cursors are now: <c>{ version, page, cursors }</c> (see <see cref="MoveCursorAsync"/>).</summary>
    public const string CursorMessage = "documentCursor";

    /// <summary>The most selections of a page that are passed on (a page with more cursors shows its first ones).</summary>
    public const int MaxSelections = 20;

    /// <summary>A page started or stopped editing a file live (<see cref="DocumentEditorsLiveUpdates"/>).</summary>
    public event Action? EditorsChanged;

    /// <summary>
    /// The text of a file edited live changed (its physical path), before it is written: for the live preview (LivePreviews). Called under
    /// the document's gate, so a listener must not wait for anything of the document.
    /// </summary>
    public event Action<string>? TextChanged;

    /// <summary>The pages that edit the file live now (none if nobody does).</summary>
    public IReadOnlyList<DocumentEditor> EditorsOf(string physicalPath)
    {
        lock (_documentsLock)
            return _documents.TryGetValue(physicalPath, out LiveDocument? document) && !document.IsClosed ? document.EditorList : [];
    }

    /// <summary>The pages that edit any file live now (for the list of open tabs).</summary>
    public HashSet<Guid> EditingPages()
    {
        lock (_documentsLock)
            return [.. _documents.Values.Where(document => !document.IsClosed).SelectMany(document => document.EditorList).Select(editor => editor.Page)];
    }

    /// <summary>Under the gate, after <see cref="LiveDocument.Editors"/> changed; <see cref="TellEditorsChanged"/> once the gate is let go.</summary>
    private static void RefreshEditorList(LiveDocument document)
        => document.EditorList = [.. document.Editors.Values
            .Where(editor => editor.PageId is not null)
            .Select(editor => new DocumentEditor(editor.PageId!.Value, editor.UserId ?? "",
                editor.User.FindFirst(UserClaims.UserName)?.Value ?? editor.UserId ?? ""))];

    private void TellEditorsChanged()
    {
        try
        {
            EditorsChanged?.Invoke();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell the pages who edits a file live");
        }
    }

    public static readonly TimeSpan WriteAfter = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan WriteAtLeastEvery = TimeSpan.FromSeconds(5);

    /// <summary>How long a document stays in memory after its last page left, for a page whose connection was lost and comes back.</summary>
    public static readonly TimeSpan KeptWithoutPages = TimeSpan.FromMinutes(1);

    private readonly object _documentsLock = new();
    private readonly Dictionary<string, LiveDocument> _documents = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, LiveDocument> _documentOf = new();
    private readonly ConcurrentDictionary<LiveDocument, ITimer> _timers = new();

    public Task StartAsync(CancellationToken cancellationToken)
    {
        connections.Disconnected += Left;
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        connections.Disconnected -= Left;
        LiveDocument[] all;
        lock (_documentsLock)
            all = [.. _documents.Values];
        foreach (LiveDocument document in all)
            await WriteIfChangedAsync(document);
    }

    // ---- Joining and leaving

    /// <summary>
    /// The page of the connection starts editing the file it has open (its <see cref="LiveConnection.EntryPath"/>). With
    /// <paramref name="since"/> (the version it last got, after its connection was lost) it gets the changes after it, otherwise (or if they
    /// are no longer known) the whole text.
    /// </summary>
    public async Task<object> JoinAsync(LiveConnection connection, int? since)
    {
        if (connection.EntryPath is not { } virtualPath || connection.PageId is not { } page)
            return Refused(texts.LiveCantEdit);

        LiveDocument? document = await OpenAsync(virtualPath, connection);
        if (document is null)
            return Refused(texts.LiveCantEdit);

        object answer;
        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed)
                return Refused(texts.LiveCantEdit);
            document.Editors[connection.Id] = connection;
            RefreshEditorList(document);
            document.EmptySince = null;
            _documentOf[connection.Id] = document;
            long lastSeq = document.LastSeqOf.GetValueOrDefault(page);
            // Where the others' cursors are, as of the version it gets
            var cursors = document.Cursors.Where(cursor => cursor.Key != page).Select(cursor => new { page = cursor.Key, cursors = cursor.Value }).ToList();
            if (since is { } known && known >= document.OldestKnownVersion && known <= document.Version)
                answer = new { ok = true, version = document.Version, lastSeq, edits = document.Log.Where(edit => edit.Version > known).Select(edit => edit.ToMessage()), cursors };
            else
            {
                string text = document.Text.ToString();
                answer = new { ok = true, version = document.Version, lastSeq, text, hash = TextHash.Of(text), cursors };
            }
        }
        finally
        {
            _ = document.Gate.Release();
        }
        TellEditorsChanged();
        return answer;
    }

    /// <summary>The page stops editing (auto-save turned off, or it is left).</summary>
    public async Task LeaveAsync(string connectionId)
    {
        if (!_documentOf.TryRemove(connectionId, out LiveDocument? document))
            return;

        bool wasLast;
        await document.Gate.WaitAsync();
        try
        {
            if (document.Editors.Remove(connectionId, out LiveConnection? left) && left.PageId is { } page
                && !document.Editors.Values.Any(editor => editor.PageId == page))
                _ = document.Cursors.Remove(page);
            RefreshEditorList(document);
            wasLast = document.Editors.Count == 0;
            if (wasLast)
                document.EmptySince = time.GetUtcNow();
        }
        finally
        {
            _ = document.Gate.Release();
        }
        TellEditorsChanged();

        // What it changed is written now rather than in a moment: the page may be closed for good
        if (wasLast)
            await WriteIfChangedAsync(document);
        Schedule(document);
    }

    private void Left(LiveConnection connection)
        => _ = Task.Run(() => LeaveAsync(connection.Id));

    /// <summary>The document of the file, read in now if nobody edits it yet; null if it can't be edited live by the page.</summary>
    private async Task<LiveDocument?> OpenAsync(string virtualPath, LiveConnection connection)
    {
        // (Held while it is edited: none of the archived folders it is in is zipped meanwhile. One that is zipped by now is unzipped by
        // loading the page again)
        (string? zipped, IDisposable uses) = await folderUses.EnterAsync(virtualPath, includingTarget: false);
        try
        {
            if (zipped is not null || paths.ToPhysicalPath(virtualPath) is not { } physicalPath || !File.Exists(physicalPath))
            {
                uses.Dispose();
                return null;
            }

            using (locks.WithUnlocks(connection.Unlocks))
            {
                if (!tree.CanOpenAndWrite(connection.User, physicalPath))
                {
                    uses.Dispose();
                    return null;
                }
            }

            // (One whose file was changed outside the app is let go of, and the file read anew)
            if (await FindCurrentAsync(physicalPath) is { } current)
            {
                uses.Dispose();
                return current;
            }

            // (The time and size before it is read: a change in between is found by the version then)
            (DateTime, long) stamp = StampOf(physicalPath);
            if (await FileVersions.ReadTextAsync(physicalPath, config.Limits.MaxTextBytes) is not { } text)
            {
                uses.Dispose();
                return null;
            }

            LiveDocument document = new(physicalPath, virtualPath, text.Replace("\r\n", "\n").Replace('\r', '\n'), text.Contains("\r\n"), uses)
            {
                DiskVersion = FileVersions.Of(text),
                DiskStamp = stamp
            };
            lock (_documentsLock)
            {
                // Another page read it meanwhile: that one counts
                if (_documents.TryGetValue(physicalPath, out LiveDocument? open) && !open.IsClosed)
                {
                    uses.Dispose();
                    return open;
                }
                _documents[physicalPath] = document;
            }

            return document;
        }
        catch
        {
            uses.Dispose();
            throw;
        }
    }

    private static object Refused(string text, string reason = "refused") => new { ok = false, reason, text };

    // ---- Changes

    /// <summary>
    /// A change of the page (its <paramref name="seq"/>-th), made on the text of <paramref name="baseVersion"/>. Answers <c>{ ok }</c>; the
    /// change itself reaches the page as everyone's does (<see cref="EditMessage"/>). <c>reason</c> "rejoin" asks the page to join again (it
    /// isn't joined, or its change is too old to be brought up to date), "refused" says it can't edit (with <c>text</c>).
    /// </summary>
    public async Task<object> EditAsync(LiveConnection connection, long seq, int baseVersion, JsonElement steps)
    {
        if (!_documentOf.TryGetValue(connection.Id, out LiveDocument? document) || connection.PageId is not { } page)
            return Refused("", "rejoin");
        if (TextOperation.FromJson(steps) is not { } operation)
            return Refused("", "rejoin");

        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed)
                return Refused(texts.LiveCantEdit);
            // Sent again after the connection was lost, but it was applied
            if (seq <= document.LastSeqOf.GetValueOrDefault(page))
                return new { ok = true };
            if (baseVersion > document.Version || baseVersion < document.OldestKnownVersion)
                return Refused("", "rejoin");

            using (locks.WithUnlocks(connection.Unlocks))
            {
                if (!tree.CanOpenAndWrite(connection.User, document.PhysicalPath))
                    return Refused(texts.LiveCantEdit);
            }

            // Brought up to date with what others changed since the text it was made on
            foreach (LiveEdit since in document.Log.Where(edit => edit.Version > baseVersion))
            {
                if (operation.BaseLength != since.Operation.BaseLength)
                    return Refused("", "rejoin");
                operation = TextOperation.Transform(operation, since.Operation).FirstAfterSecond;
            }
            if (operation.BaseLength != document.Text.Length || !operation.KeepsCharactersWhole(document.Text.Length, document.Text.CharAt))
                return Refused("", "rejoin");
            if (IsTooLarge(document, operation))
                return Refused(texts.TooLongToSave(ByteSizes.Format(config.Limits.MaxTextBytes)));

            document.LastSeqOf[page] = seq;
            await ApplyAsync(document, operation, page, seq, connection.User);
            openTabs.RecordChange(connection.User, page);
            return new { ok = true };
        }
        finally
        {
            _ = document.Gate.Release();
        }
    }

    /// <summary>
    /// Where the page's cursors are: anchor and head of each selection after each other (<paramref name="places"/>), in the text of
    /// <paramref name="version"/> (the page sends them only with none of its own changes on their way, so that is the server's text). Brought up
    /// to date with the changes since, kept (for pages that join later), and passed on to the other pages (<see cref="CursorMessage"/>), in
    /// order with the changes. Places that don't fit are dropped.
    /// </summary>
    public async Task MoveCursorAsync(LiveConnection connection, int version, JsonElement places)
    {
        if (!_documentOf.TryGetValue(connection.Id, out LiveDocument? document) || connection.PageId is not { } page
            || places.ValueKind != JsonValueKind.Array)
            return;
        List<int> read = [];
        foreach (JsonElement place in places.EnumerateArray().Take(MaxSelections * 2))
        {
            if (place.ValueKind != JsonValueKind.Number || !place.TryGetInt32(out int at) || at < 0)
                return;
            read.Add(at);
        }
        if (read.Count % 2 != 0)
            return;

        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed || version > document.Version || version < document.OldestKnownVersion)
                return;
            int[] moved = [.. read];
            foreach (LiveEdit since in document.Log.Where(edit => edit.Version > version))
            {
                for (int i = 0; i < moved.Length; i++)
                    moved[i] = since.Operation.TransformIndex(moved[i]);
            }
            int length = document.Text.Length;
            if (moved.Any(at => at > length))
                return;
            document.Cursors[page] = moved;

            object message = new { version = document.Version, page, cursors = moved };
            foreach (LiveConnection editor in document.Editors.Values.Where(editor => editor.PageId != page))
            {
                try
                {
                    await connections.SendAsync(editor, CursorMessage, message);
                }
                catch (Exception e)
                {
                    logger.LogWarning(e, "Could not send the cursor of a page of {path}", document.VirtualPath);
                }
            }
        }
        finally
        {
            _ = document.Gate.Release();
        }
    }

    /// <summary>The text of the file while it is edited live (with line breaks as LF), or null if it isn't.</summary>
    public async Task<string?> TextOfAsync(string physicalPath)
    {
        if (await FindCurrentAsync(physicalPath) is not { } document)
            return null;

        await document.Gate.WaitAsync();
        try
        {
            return document.IsClosed ? null : document.Text.ToString();
        }
        finally
        {
            _ = document.Gate.Release();
        }
    }

    /// <summary>The text as the page of the file reads it: as it is edited live, otherwise on disk. Null if it is gone or no text.</summary>
    public async Task<string?> CurrentTextOfAsync(string physicalPath)
    {
        if (await TextOfAsync(physicalPath) is { } live)
            return live;
        try
        {
            return File.Exists(physicalPath) ? await FileVersions.ReadTextAsync(physicalPath, config.Limits.MaxTextBytes) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// A save of the file (from a page that doesn't edit it live) while it is edited live. Made on the version the document is at
    /// (<paramref name="expectedVersion"/>, null: not said), it is taken as a change of the document, which its pages get, and written with the
    /// next write. Made on another one, it is refused: it would undo what was changed live since.
    /// </summary>
    public async Task<LiveSaveOutcome> TakeSaveAsync(string physicalPath, string contents, ClaimsPrincipal user, uint? expectedVersion)
    {
        if (await FindCurrentAsync(physicalPath) is not { } document)
            return LiveSaveOutcome.NotLive;

        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed)
                return LiveSaveOutcome.NotLive;
            if (expectedVersion is { } expected && TextHash.Of(document.Text.ToString()) != expected)
                return LiveSaveOutcome.Changed;
            string text = contents.Replace("\r\n", "\n").Replace('\r', '\n');
            TextOperation operation = TextOperation.Between(document.Text.ToString(), text);
            if (!operation.IsNoop)
                await ApplyAsync(document, operation, page: null, seq: 0, user);
            return LiveSaveOutcome.Taken;
        }
        finally
        {
            _ = document.Gate.Release();
        }
    }

    /// <summary>Applies the change (under the document's gate) and tells its pages.</summary>
    private async Task ApplyAsync(LiveDocument document, TextOperation operation, Guid? page, long seq, ClaimsPrincipal user)
    {
        // Only the lines it touches; one that adds or removes lines makes the whole text anew, and it is written right away
        uint? hash = null;
        if (!document.Text.TryApplyWithinLines(operation))
        {
            string text = operation.Apply(document.Text.ToString());
            document.Text.Reset(text);
            hash = TextHash.Of(text);
            document.WriteNow = true;
        }
        document.Version++;
        // The cursors stay where they were in the text around them
        foreach (int[] places in document.Cursors.Values)
        {
            for (int i = 0; i < places.Length; i++)
                places[i] = operation.TransformIndex(places[i]);
        }
        LiveEdit edit = new(document.Version, operation, page, seq, hash);
        document.Log.Add(edit);
        if (document.Log.Count > LiveDocument.LogLength)
            document.Log.RemoveAt(0);

        DateTimeOffset now = time.GetUtcNow();
        document.LastChange = now;
        document.UnwrittenSince ??= now;
        document.Authors[user.FindFirst(UserClaims.UserId)?.Value ?? ""] = user;
        Schedule(document);

        object message = edit.ToMessage();
        foreach (LiveConnection editor in document.Editors.Values)
        {
            try
            {
                await connections.SendAsync(editor, EditMessage, message);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Could not send a change of {path} to a page", document.VirtualPath);
            }
        }

        try
        {
            TextChanged?.Invoke(document.PhysicalPath);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell of a change of {path}", document.VirtualPath);
        }
    }

    /// <summary>
    /// Whether the text the change makes is longer than a text may be, as it is written (with Windows line breaks, if the file has them). What
    /// it inserts is counted in full, which is enough unless that comes near the limit: only then is the whole text made to count it.
    /// </summary>
    private bool IsTooLarge(LiveDocument document, TextOperation operation)
    {
        int max = config.Limits.MaxTextBytes;
        long breaks(LiveText text) => document.UsesCrLf ? text.LineCount - 1 : 0;
        long atMost = document.Text.Utf8Bytes + breaks(document.Text) + operation.InsertedUtf8Bytes(countingLineBreaksTwice: document.UsesCrLf);
        if (atMost <= max)
            return false;
        LiveText after = new(operation.Apply(document.Text.ToString()));
        return after.Utf8Bytes + breaks(after) > max;
    }

    /// <summary>
    /// Ctrl+S while auto-save is on: writes the whole text now, also if nothing is pending (so the file is surely what the page has).
    /// Answers <c>{ ok, version, hash }</c> of what was written, or <c>{ ok: false, text }</c>.
    /// </summary>
    public async Task<object> SaveNowAsync(LiveConnection connection)
    {
        if (!_documentOf.TryGetValue(connection.Id, out LiveDocument? document))
            return Refused(texts.LiveCantEdit);
        (FileWriteOutcome outcome, int version, uint hash) = await WriteIfChangedAsync(document, always: true);
        return outcome switch
        {
            FileWriteOutcome.Written => new { ok = true, version, hash },
            FileWriteOutcome.InUse => Refused(texts.InUse),
            // (The page is told why with the message that has it join again)
            FileWriteOutcome.Changed => Refused("", "rejoin"),
            _ => Refused(texts.GoneWhileSaving)
        };
    }
}

/// <summary>What became of a save of a file (<see cref="LiveDocuments.TakeSaveAsync"/>).</summary>
public enum LiveSaveOutcome
{
    /// <summary>Nobody edits it live: the save writes it.</summary>
    NotLive,

    /// <summary>Taken as a change of the document.</summary>
    Taken,

    /// <summary>Made on another version than the document's: refused.</summary>
    Changed
}
