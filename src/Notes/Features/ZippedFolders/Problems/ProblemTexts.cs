using Notes.Features.Operations;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// The texts about archived folders that need attention: the mark after their name, the message on their page with what admins can do about it,
/// the list, and the answers of the server. A site with texts of its own derives from this class and registers it in place of this one. The
/// script's texts are properties, with what changes in braces.
/// </summary>
public class ProblemTexts
{
    /// <summary>The part of the list of operations (with the hard drive button), and what its mark says.</summary>
    public virtual string Title => "Needs attention";

    /// <summary>What it is, in general words, for whoever may read the folder: the tooltip of the mark, and the heading of the message.</summary>
    public virtual string Name(FolderProblemKind kind) => kind switch
    {
        FolderProblemKind.FilesNextToArchive => "There are files next to its archive",
        FolderProblemKind.ArchiveNotTurnedOn => "It holds an archive, but isn't set to be archived",
        FolderProblemKind.WrongPassword => "Its password doesn't open its archive",
        FolderProblemKind.UnreadableArchive => "Its archive can't be read",
        FolderProblemKind.ArchiveChanged => "Its archive was changed while it was unzipped",
        FolderProblemKind.CopyGone => "Its unzipped copy was gone",
        FolderProblemKind.NeedsPassword => "It can't be zipped until it is unlocked",
        _ => "Zipping it failed"
    };

    /// <summary>What that means, for whoever may read the folder.</summary>
    public virtual string What(FolderProblemKind kind) => kind switch
    {
        FolderProblemKind.FilesNextToArchive => "They aren't part of what is shown here. Until this is solved, the directory can't be moved, renamed or deleted.",
        FolderProblemKind.ArchiveNotTurnedOn => "What is in the archive isn't shown here. Until this is solved, the directory can't be moved, renamed or deleted.",
        FolderProblemKind.WrongPassword => "It can't be opened, moved, renamed or deleted until this is solved.",
        FolderProblemKind.UnreadableArchive => "It can't be opened until this is solved.",
        FolderProblemKind.ArchiveChanged => "What is shown here is the unzipped copy. Until this is solved, it isn't zipped, and can't be moved, renamed or deleted.",
        FolderProblemKind.CopyGone => "The archive counts again. What was changed since it was last zipped is lost.",
        FolderProblemKind.NeedsPassword => "It stays unzipped, and readable on the disk of the server, until someone unlocks it with its password.",
        _ => "It stays unzipped. This is tried again every minute."
    };

    /// <summary>For admins: why zipping failed.</summary>
    public virtual string ZippingFailedBecause(OperationReason reason) => reason switch
    {
        OperationReason.InUse => "Something in it is in use.",
        OperationReason.NoSpace => "There is no space left on the disk.",
        _ => "The log says why."
    };

    /// <summary>The toast when it is found.</summary>
    public virtual string Found(string address, FolderProblemKind kind) => $"{address} needs attention: {InSentence(Name(kind))}";

    public virtual string OnlyAdmins => "An admin can solve this.";

    // ---- What a problem forbids

    /// <summary>Why something can't be done, for who may read the folder at the address.</summary>
    public virtual string Refused(string address, FolderProblemKind kind)
        => $"{address} needs attention before this can be done: {InSentence(Name(kind))}. An admin can solve this on its page.";

    /// <summary>The same for who may only know of it.</summary>
    public virtual string RefusedWithoutReason(string address)
        => $"{address} needs attention before this can be done. An admin can solve this on its page.";

    /// <summary>The answer to anything but a page that needs what is in a folder that can't be opened.</summary>
    public virtual string CantBeOpened(string address, FolderProblemKind kind) => $"{address} can't be opened: {InSentence(Name(kind))}.";

    /// <summary>Why it can't be renamed on the page that says it can't be opened.</summary>
    public virtual string ClosedCantBeRenamed => "It needs attention first.";

    protected static string InSentence(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    // ---- What admins are told besides

    public virtual string EntryNextToIt(string name, bool isDirectory, int files, string size, DateTime modified)
        => isDirectory ? $"{name}/ ({(files == 1 ? "1 file" : $"{files} files")}, {size}, changed {Time(modified)})" : $"{name} ({size}, changed {Time(modified)})";

    public virtual string ArchiveNow(string name, string size, DateTime modified) => $"{name} ({size}, changed {Time(modified)})";
    public virtual string MoreEntries(int count) => $"and {count} more";

    /// <summary>The time of the server, as the disk shows it there.</summary>
    protected virtual string Time(DateTime modified)
        => modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>After an entry next to the archive, once it was compared: the directory has it already.</summary>
    public virtual string SameContents => "in the directory with the same contents";

    /// <summary>The archive needs a password, and the directory isn't set to be encrypted.</summary>
    public virtual string WontBeEncrypted => "The directory isn't set to be encrypted: the next time it is zipped, its archive won't be.";

    public virtual string WillBeEncrypted => "The next time it is zipped, its archive is encrypted with the password of the directory.";

    // ---- The ways out

    public virtual string Label(ProblemSolution way) => way switch
    {
        ProblemSolution.PutIn => "Put them into the directory",
        ProblemSolution.DeleteFiles => "Delete them",
        ProblemSolution.UnzipHere => "Unzip it into the directory",
        ProblemSolution.TurnOn => "Turn archiving on",
        ProblemSolution.DeleteArchive => "Delete the archive",
        ProblemSolution.OpenWithPassword => "Open it with this password",
        ProblemSolution.TryToOpen => "Try again",
        ProblemSolution.DeleteDirectory => "Delete the directory",
        ProblemSolution.KeepCopy => "Keep the unzipped copy",
        ProblemSolution.KeepArchive => "Keep the archive",
        ProblemSolution.Confirm => "Dismiss",
        _ => "Unlock it"
    };

    /// <summary>The one that isn't a request of its own: the zip button's.</summary>
    public virtual string ZipAgain => "Try again now";

    public virtual string TurnOnInConfiguration => "Turn archiving on in the configuration";

    /// <summary>What is asked before something is deleted or replaced, or null for the others.</summary>
    public virtual string? Question(ProblemSolution way, string address) => way switch
    {
        ProblemSolution.DeleteFiles => $"The files next to the archive of {address} will be deleted. This can't be undone.",
        ProblemSolution.DeleteDirectory => $"{address} will be deleted with its archive, which can't be read. This can't be undone.",
        ProblemSolution.DeleteArchive => $"The archive in {address} will be deleted with everything in it. The other files stay. This can't be undone.",
        ProblemSolution.KeepCopy => $"The archive in {address} will be replaced the next time it is zipped. What is only in that archive is lost then.",
        ProblemSolution.KeepArchive => $"The unzipped copy of {address} will be deleted. What was changed in it and isn't in the archive is lost. This can't be undone.",
        _ => null
    };

    /// <summary>After the question of <see cref="ProblemSolution.KeepArchive"/>, where the copy was unzipped from another archive that is there too.</summary>
    public virtual string ReplacedArchives(IReadOnlyCollection<string> names)
        => $" The archive it was unzipped from ({string.Join(", ", names)}) is deleted too.";

    public virtual string ArchivePassword => "Password of the archive";
    public virtual string ShowPassword => "Show the password";

    /// <summary>Finds out which of the files next to the archive are in the directory with the same contents (<see cref="SameContents"/>).</summary>
    public virtual string Compare => "Compare them with the directory";

    public virtual string NoneTheSame => "None of them is in the directory with the same contents.";

    // ---- The answers to them

    public virtual string AdminsOnly => "Only an admin can solve this.";

    /// <summary>What is on the disk isn't what the page showed any more.</summary>
    public virtual string ChangedSince => "This changed since the page was loaded. Reload it to see what is there now.";

    public virtual string PasswordNeeded => "The archive is encrypted: its password is needed.";
    public virtual string PasswordDoesNotOpen => "This password doesn't open the archive.";

    public virtual string HoldsLinks(IReadOnlyCollection<string> names)
        => $"Links can't be kept in an archive: {string.Join(", ", names)}. Remove them on the server first.";

    /// <summary>The unzipped copy is only deleted for an archive that holds something.</summary>
    public virtual string ArchiveNotReadable => "The archive can't be read, or its password isn't known, so the unzipped copy wasn't deleted.";

    public virtual string InUse => "Something in the directory is in use. Try again later.";
    public virtual string Cancelled => "Cancelled.";
    public virtual string Failed => "This didn't work. The log of the server says why.";

    // The script's

    public virtual string FailedWithStatus => "This didn't work ({status}).";
    public virtual string ConnectionLost => "Connection lost.";
    public virtual string Open => "Open";
}

/// <summary>What an admin can do about a problem (<c>?problem=</c>, see <see cref="ProblemHandler"/>).</summary>
public enum ProblemSolution
{
    PutIn,
    DeleteFiles,
    UnzipHere,
    TurnOn,
    DeleteArchive,
    OpenWithPassword,
    TryToOpen,
    DeleteDirectory,
    KeepCopy,
    KeepArchive,
    Confirm,
    Unlock
}
