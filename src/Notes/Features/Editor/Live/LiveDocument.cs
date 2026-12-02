using System.Security.Claims;
using Notes.Features.Live;

namespace Notes.Features.Editor.Live;

/// <summary>
/// A text file that pages edit live (<see cref="LiveDocuments"/>): its text in memory, which the pages' changes are applied to in the order
/// they come in, and what is needed to bring a page's change up to date (the changes since, <see cref="Log"/>) and to write it.
/// </summary>
internal sealed class LiveDocument(string physicalPath, string virtualPath, string text, bool usesCrLf, IDisposable uses)
{
    /// <summary>How many of the latest changes are kept, for changes made on an older text and pages that connect again.</summary>
    public const int LogLength = 1000;

    /// <summary>Taken for everything below, and while the pages are told of a change (so they get the changes in order).</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>
    /// Taken while it is written, so that two writes never overtake each other. Before the <see cref="Gate"/>, never while it is held: a write
    /// may wait long, and nothing that holds the gate may wait for it.
    /// </summary>
    public SemaphoreSlim Writing { get; } = new(1, 1);

    public string PhysicalPath { get; } = physicalPath;
    public string VirtualPath { get; } = virtualPath;

    /// <summary>With line breaks as LF, as the editors have it.</summary>
    public LiveText Text { get; } = new(text);

    /// <summary>Whether the file had Windows line breaks, which it keeps when it is written.</summary>
    public bool UsesCrLf { get; } = usesCrLf;

    /// <summary>Counts the changes, from 0 for the text as it was read.</summary>
    public int Version { get; set; }

    /// <summary>The latest changes (at most <see cref="LogLength"/>), the oldest first.</summary>
    public List<LiveEdit> Log { get; } = [];

    /// <summary>The pages that edit it, by their connection.</summary>
    public Dictionary<string, LiveConnection> Editors { get; } = [];

    /// <summary>
    /// <see cref="Editors"/> as the pages of the file are told of them (<see cref="DocumentEditorsLiveUpdates"/>): a list that is replaced, not
    /// changed, so that it can be read without the gate.
    /// </summary>
    public IReadOnlyList<DocumentEditor> EditorList { get; set; } = [];

    /// <summary>
    /// Where each page's cursors are (by its page id): anchor and head of each selection after each other, as places in the text as it is now
    /// (moved along with every change).
    /// </summary>
    public Dictionary<Guid, int[]> Cursors { get; } = [];

    /// <summary>The number of the last change of each page that was applied (by its id, which stays when it connects again).</summary>
    public Dictionary<Guid, long> LastSeqOf { get; } = [];

    /// <summary>Who changed it since it was last written, by their id: the authors of the write.</summary>
    public Dictionary<string, ClaimsPrincipal> Authors { get; } = [];

    /// <summary>When the first change that isn't written yet was made (null: all is written).</summary>
    public DateTimeOffset? UnwrittenSince { get; set; }

    /// <summary>A change added or removed lines (the text was made anew): it is written right away.</summary>
    public bool WriteNow { get; set; }

    /// <summary>When it was last changed.</summary>
    public DateTimeOffset LastChange { get; set; }

    /// <summary>When the last page left (null: there are pages).</summary>
    public DateTimeOffset? EmptySince { get; set; }

    /// <summary>
    /// The version of the file as it was last read or written (<see cref="FileVersions"/>), and its time and size then: a file that differs was
    /// changed outside the app. Taken with <see cref="Writing"/>.
    /// </summary>
    public uint DiskVersion { get; set; }
    public (DateTime LastWrite, long Length) DiskStamp { get; set; }

    /// <summary>Its file was found gone, not writable or changed outside the app: it is no longer edited.</summary>
    public bool IsClosed { get; set; }

    /// <summary>The uses of the unzipped archived folders it is in, so none is zipped while it is edited.</summary>
    public IDisposable Uses { get; } = uses;

    /// <summary>The oldest version a change may be based on: the ones after it are in the log.</summary>
    public int OldestKnownVersion => Version - Log.Count;
}

/// <summary>A page that edits a document live, as the pages of the file are told of it: its page id, and whose it is.</summary>
public sealed record DocumentEditor(Guid Page, string UserId, string Name);

/// <summary>
/// A change of a live document: the version it made, and whose it was (null: a save of the file, not a page's change). The hash of the text it
/// made only where the whole text was gone through anyway (lines added or removed), as working it out goes through all of it.
/// </summary>
internal sealed record LiveEdit(int Version, TextOperation Operation, Guid? Page, long Seq, uint? Hash)
{
    /// <summary>As the pages get it (message <see cref="LiveDocuments.EditMessage"/>).</summary>
    public object ToMessage() => new { version = Version, ops = Operation.ToJson(), page = Page, seq = Seq, hash = Hash };
}

/// <summary>
/// The check that the page's text is the server's: FNV-1a over the UTF-16 code units, which the page works out the same way (text-operation.ts)
/// and quickly. It is about finding a mistake, not about safety.
/// </summary>
public static class TextHash
{
    public static uint Of(string text)
    {
        uint hash = 2166136261;
        foreach (char character in text)
        {
            hash ^= character;
            hash *= 16777619;
        }

        return hash;
    }
}
