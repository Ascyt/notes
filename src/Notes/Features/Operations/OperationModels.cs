using Notes.Features.ZippedFolders;

namespace Notes.Features.Operations;

/// <summary>What a <see cref="StorageOperation"/> is, for its title.</summary>
public enum OperationKind
{
    /// <summary>An archived folder being zipped.</summary>
    Zipping,

    /// <summary>An archived folder being unzipped.</summary>
    Unzipping,

    /// <summary>An archive being made to be downloaded.</summary>
    PreparingDownload,

    /// <summary>An uploaded archive being unzipped into a folder.</summary>
    UnzippingUpload,

    Copying,
    Moving,
    Deleting,

    /// <summary>A directory being renamed.</summary>
    Renaming,

    // What admins do about an archived folder that needs attention (ZippedFolders.Problems)

    /// <summary>What is next to the archive of an archived folder being put into the folder.</summary>
    PuttingIntoArchived,

    /// <summary>What is next to the archive of an archived folder being deleted.</summary>
    DeletingNextToArchive,

    /// <summary>The archive in a directory that isn't archived being unzipped into it.</summary>
    UnzippingIntoDirectory,

    /// <summary>The archive in a directory that isn't archived being deleted.</summary>
    DeletingArchive,

    /// <summary>The unzipped copy of an archived folder being deleted, as its archive is kept.</summary>
    DeletingUnzippedCopy,

    /// <summary>What zipping or unzipping left when the app stopped being overwritten and deleted (at the start, in the background).</summary>
    DeletingLeftovers,

    /// <summary>An archived folder becoming an ordinary one again (its archiving was turned off).</summary>
    TurningOff,

    /// <summary>The items of a list being changed to follow its new definition (<see cref="Lists.Changes.ItemsMigrator"/>).</summary>
    ChangingItems
}

/// <summary>How an operation ended.</summary>
public enum OperationOutcome
{
    Done,

    /// <summary>Cancelled, or stopped before it was done without anything going wrong (a zipping stopped as the folder was opened).</summary>
    Stopped,

    Failed
}

/// <summary>Why an operation was stopped or failed, as far as it can be told in a few words.</summary>
public enum OperationReason
{
    /// <summary>Not known; what went wrong is in the log.</summary>
    Unknown,

    /// <summary>It is told where it was asked for (the answer to the request, the mark of an upload), and isn't in the log.</summary>
    ToldElsewhere,

    /// <summary>By someone, in the list of operations.</summary>
    Cancelled,

    /// <summary>Storage operations were switched off (<see cref="Switching.StorageOperationsSwitch"/>).</summary>
    SwitchedOff,

    /// <summary>A zipping, as the folder was opened meanwhile.</summary>
    Opened,

    /// <summary>Something uses what it needs (a request, or a file open on the server).</summary>
    InUse,

    /// <summary>An encrypted folder whose password the app doesn't know now.</summary>
    NeedsPassword,

    /// <summary>The disk is full. (Told to admins only: it is about how the site is run.)</summary>
    NoSpace,

    /// <summary>The archive can't be read.</summary>
    Damaged,

    /// <summary>The folder has a problem that an admin has to solve first (<see cref="ZippedFolders.Problems.FolderProblem"/>).</summary>
    NeedsAttention
}

/// <summary>How an operation ended, and what came of it, for the toast that says so.</summary>
public sealed record OperationEnd(OperationOutcome Outcome, OperationReason Reason = OperationReason.Unknown)
{
    /// <summary>How large what it worked on was before (what was unzipped, for a zipping; the archive, for an unzipping), where that is known.</summary>
    public long? BytesBefore { get; init; }

    /// <summary>How large what it made is, where that is known.</summary>
    public long? BytesAfter { get; init; }

    /// <summary>How many entries it took, where that is counted.</summary>
    public int? Entries { get; init; }

    /// <summary>
    /// What there is to say of how it ended, as the answer to the request would have said it: for who started it, if that was answered before
    /// (<see cref="OperationAnnouncement.IsAnsweredAlready"/>). It may name what only they may know of.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>Who cancelled it, if someone did.</summary>
    public string? CancelledById { get; init; }

    public string? CancelledByName { get; init; }

    public bool IsDone => Outcome == OperationOutcome.Done;

    public static OperationEnd Failed(Exception error) => new(OperationOutcome.Failed, ReasonOf(error));

    /// <summary>What went wrong, by the error the system gave.</summary>
    public static OperationReason ReasonOf(Exception error)
    {
        if (error is ArchiveUnreadableException)
            return OperationReason.Damaged;
        if (error is not IOException)
            return OperationReason.Unknown;
        // Windows: ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL, ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION; elsewhere: ENOSPC, EDQUOT (Linux)
        int code = error.HResult & 0xFFFF;
        return OperatingSystem.IsWindows()
            ? code switch { 39 or 112 => OperationReason.NoSpace, 32 or 33 => OperationReason.InUse, _ => OperationReason.Unknown }
            : error.HResult switch { 28 or 122 => OperationReason.NoSpace, _ => OperationReason.Unknown };
    }
}

/// <summary>
/// What work is done for, where it isn't asked for on its own: it is part of another operation (the zipping that a move needs), or one of
/// several done in one go (the idle folders). Either way it has no toasts of its own.
/// </summary>
public sealed record OperationContext(StorageOperation? PartOf = null, OperationBatch? Batch = null)
{
    /// <summary>Part of the operation, or on its own where there is none.</summary>
    public static OperationContext? For(StorageOperation? outer) => outer is null ? null : new OperationContext(outer);
}

/// <summary>One operation of an <see cref="OperationAnnouncement"/>: what it is and where, and how it ended (null: it began).</summary>
public sealed record AnnouncedOperation(OperationKind Kind, string VirtualPath, string PhysicalPath, IReadOnlyList<string> AlsoAt,
    bool AdminsOnly, OperationEnd? End)
{
    /// <summary>Whether what it worked on is at <see cref="PhysicalPath"/> now, no longer at <see cref="VirtualPath"/> (a rename).</summary>
    public bool HasMoved { get; init; }
}

/// <summary>
/// One or several operations (of one kind, asked for together) began, or ended: what the toasts of <see cref="OperationNotifications"/> say.
/// </summary>
/// <param name="Id">The same for the beginning and the end.</param>
/// <param name="UserId">Who started them; null for the app.</param>
public sealed record OperationAnnouncement(Guid Id, IReadOnlyList<AnnouncedOperation> Operations, string? UserId, string? UserName,
    bool HasEnded)
{
    /// <summary>
    /// Whether the request that asked for it was answered before it ended (<see cref="EarlyAnswer"/>): this is what tells who started it how
    /// it ended, wherever they are now.
    /// </summary>
    public bool IsAnsweredAlready { get; init; }
}

/// <summary>An entry that an operation works on.</summary>
/// <param name="VirtualPath">Where it is, or will be.</param>
/// <param name="ComesFrom">For one that isn't there yet: the virtual path of what is copied or moved there.</param>
public sealed record OperationEntry(string VirtualPath, string? ComesFrom = null);
