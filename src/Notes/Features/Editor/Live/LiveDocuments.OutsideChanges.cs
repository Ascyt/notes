using System.Text;
using Notes.Features.Live;

namespace Notes.Features.Editor.Live;

/// <summary>A live document's file changed outside the app, which wins (<see cref="LiveDocuments"/>).</summary>
public sealed partial class LiveDocuments
{
    // ---- Changes made outside the app

    private static (DateTime LastWrite, long Length) StampOf(string physicalPath)
    {
        FileInfo info = new(physicalPath);
        return info.Exists ? (info.LastWriteTimeUtc, info.Length) : default;
    }

    /// <summary>
    /// Whether the file is no longer as the document last read or wrote it (with <see cref="LiveDocument.Writing"/> taken). Only its time and
    /// size unless they changed; then its version, so that a file only touched doesn't count. A file that is gone doesn't count either (the
    /// write finds that out).
    /// </summary>
    private async Task<bool> IsChangedOutsideAsync(LiveDocument document)
    {
        (DateTime, long) stamp = StampOf(document.PhysicalPath);
        if (stamp == default || stamp == document.DiskStamp)
            return false;
        uint? version = await FileVersions.OfFileAsync(document.PhysicalPath, config.Limits.MaxTextBytes);
        if (version == document.DiskVersion)
        {
            document.DiskStamp = stamp;
            return false;
        }
        return true;
    }

    /// <summary>
    /// The document of the file, unless there is none or its file was changed outside the app (then it is let go of). Never waits for a write
    /// that is under way (which may wait long, for the lock of the file): that one finds a change outside the app itself, before it writes.
    /// </summary>
    private async Task<LiveDocument?> FindCurrentAsync(string physicalPath)
    {
        LiveDocument? document;
        lock (_documentsLock)
            _ = _documents.TryGetValue(physicalPath, out document);
        if (document is null || document.IsClosed)
            return null;

        bool changed;
        if (!await document.Writing.WaitAsync(0))
            return document;
        try
        {
            changed = await IsChangedOutsideAsync(document);
        }
        finally
        {
            _ = document.Writing.Release();
        }
        if (!changed)
            return document;

        // (Not under the write: see WriteIfChangedAsync)
        await LetGoChangedOutsideAsync(document, hadUnwritten: false);
        return null;
    }

    /// <summary>
    /// The file was changed outside the app: it wins. The document's text is kept in the app's temporary files if it had changes that weren't
    /// written (<paramref name="hadUnwritten"/>: a write of them was refused), the document is let go of, and its pages join again.
    /// </summary>
    private async Task LetGoChangedOutsideAsync(LiveDocument document, bool hadUnwritten)
    {
        string text;
        bool keeps;
        LiveConnection[] editors;
        await document.Gate.WaitAsync();
        try
        {
            if (document.IsClosed)
                return;
            document.IsClosed = true;
            text = document.Text.ToString();
            keeps = hadUnwritten || document.UnwrittenSince is not null;
            editors = [.. document.Editors.Values];
        }
        finally
        {
            _ = document.Gate.Release();
        }

        if (keeps)
        {
            string? kept = Keep(document, text);
            logger.LogWarning("{path} was changed outside the app while it was edited live: the file wins, the changes that weren't written are kept in {kept}",
                document.VirtualPath, kept ?? "(nothing, keeping them failed)");
        }
        else
            logger.LogInformation("{path} was changed outside the app while it was edited live: the file wins (all changes were written)", document.VirtualPath);

        // (Let go of first, so that the pages that join again get a document read anew)
        await LetGoAsync(document);
        foreach (LiveConnection editor in editors)
        {
            try
            {
                await connections.SendAsync(editor, RejoinMessage, new { text = texts.ChangedOutside });
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Could not tell a page of {path} to join again", document.VirtualPath);
            }
        }
    }

    /// <summary>Writes the text into the temporary files of its location, under the time and the file's name. Where, or null if that failed.</summary>
    private string? Keep(LiveDocument document, string text)
    {
        try
        {
            string directory = locations.TempDirectoryFor(document.PhysicalPath, KeptKind);
            _ = Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, time.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff") + "-" + Path.GetFileName(document.PhysicalPath));
            File.WriteAllText(path, document.UsesCrLf ? text.Replace("\n", "\r\n") : text, new UTF8Encoding(false));
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Keeping the text of {path}, which was changed outside the app, failed", document.VirtualPath);
            return null;
        }
    }
}
