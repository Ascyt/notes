using System.Security.Claims;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Live;

namespace Notes.Features.Editor.Live;

/// <summary>Writing a live document: when, and how it ends (<see cref="LiveDocuments"/>).</summary>
public sealed partial class LiveDocuments
{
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
    /// <remarks>
    /// The write is waited for first, and only then is what is written taken under the gate, for a moment: a write may wait long (for the
    /// lock of the file, <see cref="EntryLocks"/>, while an operation above it runs), and the gate held meanwhile would hold up every change
    /// of the pages, and every page of the file that is loaded. Writes still happen in the order of what they write: each takes it once the
    /// one before is done.
    /// </remarks>
    private async Task<(FileWriteOutcome Outcome, int Version, uint Hash)> WriteIfChangedAsync(LiveDocument document, bool always = false)
    {
        string contents;
        ClaimsPrincipal[] authors;
        int version;
        uint hash;
        FileWriteOutcome outcome;
        await document.Writing.WaitAsync();
        try
        {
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
            }
            finally
            {
                _ = document.Gate.Release();
            }

            try
            {
                // (Not over a change made outside the app: checked under the lock of the write, so that none comes in between)
                outcome = await writer.WriteAsync(document.PhysicalPath, new UTF8Encoding(false).GetBytes(contents), contents, authors,
                    () => true, async () => !await IsChangedOutsideAsync(document));
                if (outcome == FileWriteOutcome.Written)
                {
                    document.DiskVersion = FileVersions.Of(contents);
                    document.DiskStamp = StampOf(document.PhysicalPath);
                }
            }
            catch (Exception e)
            {
                logger.LogError(e, "Writing {path}, which is edited live, failed: tried again in a moment", document.VirtualPath);
                outcome = FileWriteOutcome.InUse;
            }
        }
        finally
        {
            _ = document.Writing.Release();
        }

        // What follows takes the gate and may let the document go, so only once the write is let go of
        switch (outcome)
        {
            case FileWriteOutcome.Written:
                break;
            case FileWriteOutcome.InUse:
                await TryAgainLaterAsync(document, authors);
                break;
            case FileWriteOutcome.Changed:
                await LetGoChangedOutsideAsync(document, hadUnwritten: true);
                break;
            default:
                logger.LogWarning("{path}, which is edited live, could not be written ({outcome}): it is no longer edited", document.VirtualPath,
                    outcome);
                await CloseAsync(document, texts.GoneWhileSaving);
                break;
        }
        return (outcome, version, hash);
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
            // (Only where it is still this one: a page may have joined the one read anew meanwhile)
            foreach (string connectionId in document.Editors.Keys)
                _ = _documentOf.TryRemove(KeyValuePair.Create(connectionId, document));
            document.Editors.Clear();
            document.Cursors.Clear();
            RefreshEditorList(document);
        }
        finally
        {
            _ = document.Gate.Release();
        }
        TellEditorsChanged();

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
