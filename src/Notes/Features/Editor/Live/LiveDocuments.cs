using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Live;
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
/// </remarks>
public sealed class LiveDocuments(LiveConnections connections, IPathService paths, AccessTree tree, PasswordLocks locks, ArchivedFolders archives,
    FileContentsWriter writer, Config config, EditorTexts texts, TimeProvider time, ILogger<LiveDocuments> logger) : IHostedService
{
    /// <summary>A change of a document, to its pages (see <see cref="LiveEdit.ToMessage"/>).</summary>
    public const string EditMessage = "documentEdit";

    /// <summary>The document can no longer be edited (its file is gone, or may no longer be written): <c>{ text }</c>.</summary>
    public const string ClosedMessage = "documentClosed";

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

        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed)
                return Refused(texts.LiveCantEdit);
            document.Editors[connection.Id] = connection;
            document.EmptySince = null;
            _documentOf[connection.Id] = document;
            long lastSeq = document.LastSeqOf.GetValueOrDefault(page);
            if (since is { } known && known >= document.OldestKnownVersion && known <= document.Version)
                return new { ok = true, version = document.Version, lastSeq, edits = document.Log.Where(edit => edit.Version > known).Select(edit => edit.ToMessage()) };
            string text = document.Text.ToString();
            return new { ok = true, version = document.Version, lastSeq, text, hash = TextHash.Of(text) };
        }
        finally
        {
            _ = document.Gate.Release();
        }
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
            _ = document.Editors.Remove(connectionId);
            wasLast = document.Editors.Count == 0;
            if (wasLast)
                document.EmptySince = time.GetUtcNow();
        }
        finally
        {
            _ = document.Gate.Release();
        }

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
        (string? zipped, IDisposable uses) = await archives.EnterAsync(virtualPath, includingTarget: false);
        try
        {
            if (zipped is not null || paths.ToPhysicalPath(virtualPath) is not { } physicalPath || !File.Exists(physicalPath))
            {
                uses.Dispose();
                return null;
            }

            using (locks.WithUnlocks(connection.Unlocks))
            {
                if (!tree.GetAccess(connection.User, physicalPath).CanWrite)
                {
                    uses.Dispose();
                    return null;
                }
            }

            lock (_documentsLock)
            {
                if (_documents.TryGetValue(physicalPath, out LiveDocument? open) && !open.IsClosed)
                {
                    uses.Dispose();
                    return open;
                }
            }

            if (await FileVersions.ReadTextAsync(physicalPath, config.Limits.MaxTextBytes) is not { } text)
            {
                uses.Dispose();
                return null;
            }

            LiveDocument document = new(physicalPath, virtualPath, text.Replace("\r\n", "\n").Replace('\r', '\n'), text.Contains("\r\n"), uses);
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
                if (!tree.GetAccess(connection.User, document.PhysicalPath).CanWrite)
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
            return new { ok = true };
        }
        finally
        {
            _ = document.Gate.Release();
        }
    }

    /// <summary>The text of the file while it is edited live (with line breaks as LF), or null if it isn't.</summary>
    public async Task<string?> TextOfAsync(string physicalPath)
    {
        LiveDocument? document;
        lock (_documentsLock)
            _ = _documents.TryGetValue(physicalPath, out document);
        if (document is null)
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

    /// <summary>
    /// A save of the file (from a page that doesn't edit it live) while it is edited live. Made on the version the document is at
    /// (<paramref name="expectedVersion"/>, null: not said), it is taken as a change of the document, which its pages get, and written with the
    /// next write. Made on another one, it is refused: it would undo what was changed live since.
    /// </summary>
    public async Task<LiveSaveOutcome> TakeSaveAsync(string physicalPath, string contents, ClaimsPrincipal user, uint? expectedVersion)
    {
        LiveDocument? document;
        lock (_documentsLock)
            _ = _documents.TryGetValue(physicalPath, out document);
        if (document is null)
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
            _ => Refused(texts.GoneWhileSaving)
        };
    }

    // ---- Writing

    /// <summary>Sets the document's timer to when it has to be written, or let go of, next.</summary>
    private void Schedule(LiveDocument document)
    {
        ITimer timer = _timers.GetOrAdd(document, _ => time.CreateTimer(_ => _ = Task.Run(() => OnTimerAsync(document)), null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset? due = null;
        if (document.UnwrittenSince is { } unwrittenSince)
            due = document.WriteNow ? now : Min(document.LastChange + WriteAfter, unwrittenSince + WriteAtLeastEvery);
        if (document.EmptySince is { } emptySince)
            due = Min(due ?? DateTimeOffset.MaxValue, emptySince + KeptWithoutPages);
        if (due is { } at)
            _ = timer.Change(at > now ? at - now : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private async Task OnTimerAsync(LiveDocument document)
    {
        try
        {
            DateTimeOffset now = time.GetUtcNow();
            if (document.UnwrittenSince is { } unwrittenSince
                && (document.WriteNow || now >= document.LastChange + WriteAfter || now >= unwrittenSince + WriteAtLeastEvery
                    || document.EmptySince is not null))
                await WriteIfChangedAsync(document);

            if (document.EmptySince is { } emptySince && now >= emptySince + KeptWithoutPages && document.UnwrittenSince is null)
                await LetGoAsync(document);
            else if (!document.IsClosed)
                Schedule(document);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Writing {path}, which is edited live, failed", document.VirtualPath);
            Schedule(document);
        }
    }

    /// <summary>
    /// Writes what was changed since the last write, if anything was (<paramref name="always"/>: also if nothing was). Says how it ended,
    /// and the version and hash of what it wrote.
    /// </summary>
    private async Task<(FileWriteOutcome Outcome, int Version, uint Hash)> WriteIfChangedAsync(LiveDocument document, bool always = false)
    {
        string contents;
        ClaimsPrincipal[] authors;
        int version;
        uint hash;
        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed)
                return (FileWriteOutcome.Gone, 0, 0);
            version = document.Version;
            string text = document.Text.ToString();
            hash = TextHash.Of(text);
            document.WriteNow = false;
            if (document.UnwrittenSince is null && !always)
                return (FileWriteOutcome.Written, version, hash);
            contents = document.UsesCrLf ? text.Replace("\n", "\r\n") : text;
            authors = [.. document.Authors.Values];
            document.Authors.Clear();
            document.UnwrittenSince = null;
            // (Taken before the gate is let go, so that writes happen in the order of what they write)
            await document.Writing.WaitAsync();
        }
        finally
        {
            _ = document.Gate.Release();
        }

        try
        {
            FileWriteOutcome outcome = await writer.WriteAsync(document.PhysicalPath, new UTF8Encoding(false).GetBytes(contents), contents, authors,
                () => true);
            switch (outcome)
            {
                case FileWriteOutcome.Written:
                    break;
                case FileWriteOutcome.InUse:
                    await TryAgainLaterAsync(document, authors);
                    break;
                default:
                    logger.LogWarning("{path}, which is edited live, could not be written ({outcome}): it is no longer edited", document.VirtualPath,
                        outcome);
                    await CloseAsync(document, texts.GoneWhileSaving);
                    break;
            }
            return (outcome, version, hash);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Writing {path}, which is edited live, failed: tried again in a moment", document.VirtualPath);
            await TryAgainLaterAsync(document, authors);
            return (FileWriteOutcome.InUse, version, hash);
        }
        finally
        {
            _ = document.Writing.Release();
        }
    }

    private async Task TryAgainLaterAsync(LiveDocument document, ClaimsPrincipal[] authors)
    {
        await document.Gate.WaitAsync();
        try
        {
            foreach (ClaimsPrincipal author in authors)
                _ = document.Authors.TryAdd(author.FindFirst(UserClaims.UserId)?.Value ?? "", author);
            DateTimeOffset now = time.GetUtcNow();
            document.UnwrittenSince ??= now;
            document.LastChange = now;
        }
        finally
        {
            _ = document.Gate.Release();
        }
        Schedule(document);
    }

    /// <summary>It can't be edited any longer: its pages are told why, and it is let go of.</summary>
    private async Task CloseAsync(LiveDocument document, string why)
    {
        await document.Gate.WaitAsync();
        try
        {
            document.IsClosed = true;
            foreach (LiveConnection editor in document.Editors.Values)
                await connections.SendAsync(editor, ClosedMessage, new { text = why });
        }
        finally
        {
            _ = document.Gate.Release();
        }
        await LetGoAsync(document);
    }

    private async Task LetGoAsync(LiveDocument document)
    {
        await document.Gate.WaitAsync();
        try
        {
            // A page came back meanwhile
            if (!document.IsClosed && document.Editors.Count > 0)
                return;
            document.IsClosed = true;
            foreach (string connectionId in document.Editors.Keys)
                _ = _documentOf.TryRemove(connectionId, out _);
            document.Editors.Clear();
        }
        finally
        {
            _ = document.Gate.Release();
        }

        lock (_documentsLock)
        {
            if (_documents.TryGetValue(document.PhysicalPath, out LiveDocument? kept) && kept == document)
                _ = _documents.Remove(document.PhysicalPath);
        }
        if (_timers.TryRemove(document, out ITimer? timer))
            timer.Dispose();
        document.Uses.Dispose();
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
