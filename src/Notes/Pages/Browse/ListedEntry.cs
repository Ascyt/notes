using Notes.Features.HistoryViewing.Changes;
using Notes.Features.Markdown.Titles;

namespace Notes.Pages.Browse;

/// <summary>How an entry of the listing is shown.</summary>
public enum ListedKind
{
    /// <summary>A link to it, and it can be selected.</summary>
    Open,

    /// <summary>Only its name, with a lock: the user may not read it.</summary>
    Locked,

    /// <summary>
    /// Its name, with a lock of its own: a password locks it, which opening it asks for (it, or a directory above, that the user could
    /// otherwise read). It can't be selected.
    /// </summary>
    PasswordLocked,

    /// <summary>In an earlier state: only its name, with a crossed-out calendar, as its history can't be seen.</summary>
    NoHistory,
}

/// <summary>An entry of the listing.</summary>
/// <param name="Path">Its physical path.</param>
/// <param name="Kind">How it is shown. Only an open entry can be opened or selected.</param>
/// <param name="ExistsNow">In an earlier state: whether there is an entry at its path now, which an entry without history still links to.</param>
/// <param name="Mark">In the changes of a commit: what it did to the entry (null for a directory with changes below it, and elsewhere).</param>
public sealed record ListedEntry(string Path, ListedKind Kind, bool ExistsNow = true, ChangeMark? Mark = null)
{
    /// <summary>
    /// The name it is shown with in place of its own, or null for its own: its title, or the title of a markdown file (<see
    /// cref="MarkdownTitles"/>). Only for an entry that can be opened, as either is more than its name and kind.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>Whether it is pinned: listed under Pinned, at the top of the listing (as it is now only).</summary>
    public bool IsPinned { get; init; }

    /// <summary>Whether it is a list. Only told of a directory that can be opened.</summary>
    public bool IsList { get; init; }

    /// <summary>
    /// Whether its link leads to its editor (<c>?edit</c>) rather than its rendered view: a Markdown file whose <c>openMarkdownIn</c> is
    /// <c>editor</c> (as it is now only).
    /// </summary>
    public bool OpensInEditor { get; init; }

    /// <summary>Whether pointing at its name shows a card with what is in it (<see cref="Features.Markdown.Cards.EntryCards"/>; as it is now only).</summary>
    public bool HasCard { get; init; }

    /// <summary>
    /// Whether it has a password of its own that is unlocked, which an open lock after its name shows. Only for an entry that can be opened (as
    /// it is now): one that is still locked has its lock instead.
    /// </summary>
    public bool IsUnlocked { get; init; }

    /// <summary>
    /// How it is kept if it is an archived folder (zipped or unzipped now), which a zipper after its name shows; otherwise null. Only for an
    /// entry that can be opened.
    /// </summary>
    public Features.ZippedFolders.ArchiveState? Archived { get; init; }

    /// <summary>Whether that archive is encrypted, which a shield in place of the zipper shows.</summary>
    public bool ArchiveEncrypted { get; init; }

    /// <summary>What is wrong with it if it is an archived folder that needs attention, which a triangle after its name shows; otherwise null.</summary>
    public Features.ZippedFolders.Problems._ProblemMark? Problem { get; init; }

    /// <summary>How far the step got that its zipping is at (0 to 1), while <see cref="Archived"/> is <c>Zipping</c>.</summary>
    public double ZipProgress { get; init; }

    /// <summary>
    /// An uploaded archive being unzipped, with how far the step got that it is at (0 to 1), which a bar after its name shows; otherwise null. Only for a file
    /// that can be opened.
    /// </summary>
    public double? UnzipProgress { get; init; }

    /// <summary>Why unzipping the uploaded archive failed, which a red mark after its name shows; otherwise null.</summary>
    public string? UnzipError { get; init; }

    /// <summary>
    /// Whether the permissions don't list it for the user, which a crossed-out link after its name shows. Only an admin sees such an entry in
    /// a listing, having asked for them (<see cref="DirectoryView.ShowsUnlisted"/>).
    /// </summary>
    public bool IsUnlisted { get; init; }

    public bool CanOpen => Kind == ListedKind.Open;
}

/// <summary>The kinds of entries a listing has, each a part of its own, ordered on its own, with numbers and shortcuts of its own.</summary>
public enum EntryType
{
    Directory,
    File,

    /// <summary>The images, videos and audio (<see cref="MediaEntries"/>), shown as a grid.</summary>
    Media
}
