using System.Security.Claims;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.History;

namespace Notes.Features.Editor;

/// <summary>How writing new contents into a file ended.</summary>
public enum FileWriteOutcome
{
    Written,

    /// <summary>The file was renamed, moved or deleted meanwhile: nothing was written.</summary>
    Gone,

    /// <summary>Whoever writes it may no longer: nothing was written.</summary>
    Forbidden,

    /// <summary>
    /// An operation works on it (it is being moved, say), or it is held open by someone who doesn't let it be replaced (only on Windows):
    /// nothing was written.
    /// </summary>
    InUse,

    /// <summary>It isn't at the version the new contents were made on (someone else saved it meanwhile): nothing was written.</summary>
    Changed
}

/// <summary>
/// Puts new contents in place of a file's, for a save (<see cref="SaveHandler"/>) and for a file edited live (<see cref="Live.LiveDocuments"/>).
/// </summary>
/// <remarks>
/// The check and the write happen under the lock of the file (<see cref="EntryLocks"/>), so that it can't be renamed, moved or deleted, nor
/// the configurations above it changed, in between: the save would otherwise make a new file where it was, without asking whether one may be
/// created there. Saves of other files, and changes elsewhere, don't wait for it. The new contents replace the file in one step, so that
/// whoever reads it meanwhile gets the old text or the new one, never half of it. (Not quite on Windows, where the file is missing for a
/// moment while it is replaced.)
/// </remarks>
public sealed class FileContentsWriter(EntryLocations locations, EntryLocks entryLocks, HistoryService history)
{
    /// <summary>A file was written (its physical path), once its lock is let go: for the live preview (LivePreviews).</summary>
    public event Action<string>? Written;

    /// <param name="authors">Who changed it (several, for a file edited live): each is an author of it in the history.</param>
    /// <param name="mayWrite">Asked under the lock: whether it may still be written.</param>
    /// <param name="isAtVersion">Asked under the lock, after <paramref name="mayWrite"/>: whether it is at the version they were made on.</param>
    public async Task<FileWriteOutcome> WriteAsync(string physicalPath, byte[] bytes, string contents, IReadOnlyList<ClaimsPrincipal> authors,
        Func<bool> mayWrite, Func<Task<bool>>? isAtVersion = null)
    {
        IDisposable held;
        try
        {
            held = await entryLocks.EnterOrRefuseAsync(physicalPath);
        }
        catch (EntriesBusyException)
        {
            return FileWriteOutcome.InUse;
        }
        using (held)
        {
            if (!File.Exists(physicalPath))
                return FileWriteOutcome.Gone;
            if (!mayWrite())
                return FileWriteOutcome.Forbidden;
            if (isAtVersion is not null && !await isAtVersion())
                return FileWriteOutcome.Changed;

            foreach (ClaimsPrincipal author in authors)
                history.BeforeChange(author, [physicalPath], contents);
            if (!await ReplaceContentsAsync(physicalPath, bytes))
                return FileWriteOutcome.InUse;
            foreach (ClaimsPrincipal author in authors)
                history.AfterChange(author, [physicalPath], HistoryChangeKind.Save);
        }

        Written?.Invoke(physicalPath);
        return FileWriteOutcome.Written;
    }

    /// <summary>
    /// New contents for several files, which all take their places at once or not at all. For whoever holds the locks of their
    /// directories, checked that they may be written, and tells the history.
    /// </summary>
    public FileContentsBatch BeginBatch()
    {
        string name = Guid.NewGuid().ToString("N");
        return new FileContentsBatch(path => Path.Combine(locations.TempDirectoryFor(Path.GetDirectoryName(path)!, "items"), name), path => Written?.Invoke(path));
    }

    /// <summary>
    /// Writes the contents into the app's data of the file's location (the root or a bridge, where no listing shows them) and puts them in
    /// place of the file. That is the same volume, so it is a rename. <see cref="File.Replace(string, string, string?)"/> rather than a move:
    /// only it replaces a file on Windows that is open for reading (by a reader that allows it to be deleted, as the app's own do), and it
    /// never makes a file where there is none. False if the file is held open by someone who doesn't let it be replaced (only on Windows).
    /// </summary>
    private async Task<bool> ReplaceContentsAsync(string physicalPath, byte[] bytes)
    {
        string temp = Path.Combine(locations.TempDirectoryFor(physicalPath, "save"), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        try
        {
            await File.WriteAllBytesAsync(temp, bytes);
            try
            {
                File.Replace(temp, physicalPath, destinationBackupFileName: null);
            }
            // (A failure to write the temporary file, such as a full disk, is no conflict and is let through)
            catch (IOException)
            {
                return false;
            }
            return true;
        }
        finally
        {
            // Left behind only if the move didn't happen
            File.Delete(temp);
        }
    }
}
