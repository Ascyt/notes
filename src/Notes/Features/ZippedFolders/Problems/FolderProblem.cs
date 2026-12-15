using Notes.Features.Operations;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// What the app can find with an archived folder that it can't explain by itself, or can't go on from (docs/development/storage-operations.md,
/// Directories that need attention).
/// </summary>
public enum FolderProblemKind
{
    /// <summary>It holds files or directories next to its archive (or next to its configuration, while it is unzipped).</summary>
    FilesNextToArchive,

    /// <summary>Its configuration says it isn't archived, and it holds an archive that can't just be unzipped into place.</summary>
    ArchiveNotTurnedOn,

    /// <summary>The password that is right for the folder doesn't open its archive (or it has none, and the archive needs one).</summary>
    WrongPassword,

    /// <summary>The archive is damaged.</summary>
    UnreadableArchive,

    /// <summary>While it is unzipped, another archive than the one it was unzipped from is there.</summary>
    ArchiveChanged,

    /// <summary>It was unzipped, and its unzipped copy was gone.</summary>
    CopyGone,

    /// <summary>It is unzipped, encrypted and idle, and can't be zipped as its password isn't known.</summary>
    NeedsPassword,

    /// <summary>Zipping it failed the last time.</summary>
    LastZippingFailed
}

/// <param name="Found">
/// What was found, as far as it was looked at (the names next to the archive, say): another problem of the same kind if this differs.
/// </param>
public sealed record FolderProblem(FolderProblemKind Kind, string Found = "")
{
    /// <summary>Why zipping failed, for <see cref="FolderProblemKind.LastZippingFailed"/>.</summary>
    public OperationReason? Reason { get; init; }

    /// <summary>Whether the folder can't be opened because of it.</summary>
    public bool KeepsItClosed => Kind is FolderProblemKind.WrongPassword or FolderProblemKind.UnreadableArchive;

    /// <summary>Whether the change of the folder (or of what it is in) has to wait until it is solved.</summary>
    public bool Forbids(FolderChange change) => Kind switch
    {
        FolderProblemKind.FilesNextToArchive or FolderProblemKind.ArchiveNotTurnedOn or FolderProblemKind.WrongPassword
            or FolderProblemKind.ArchiveChanged => true,
        // (Deleting it is the way out of that)
        FolderProblemKind.UnreadableArchive => change != FolderChange.Delete,
        _ => false
    };
}

/// <summary>What is about to be done with a folder, for <see cref="FolderProblem.Forbids"/>.</summary>
public enum FolderChange
{
    MoveOrRename,
    Delete,

    /// <summary>Archiving is turned off.</summary>
    TurningOff
}

/// <summary>A folder (physical, where its archive is) with one of its problems.</summary>
public sealed record FolderWithProblem(string Folder, FolderProblem Problem);
