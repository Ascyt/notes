namespace Notes.Features.ZippedFolders.Problems;

/// <summary>What came of solving a problem of a folder.</summary>
public enum SolvingResult
{
    Solved,

    /// <summary>The problem is gone, or what is on the disk isn't what was decided about: nothing was changed.</summary>
    ChangedSince,

    /// <summary>Something uses what would have to move: nothing was changed.</summary>
    InUse,

    /// <summary>The archive is encrypted, and no password was given (nor is one known).</summary>
    PasswordNeeded,

    PasswordDoesNotOpen,

    /// <summary>What was to go into the folder has links (<see cref="Solving.Names"/>), which no archive keeps.</summary>
    HoldsLinks,

    /// <summary>The archive that was to be unzipped or kept can't be opened.</summary>
    ArchiveNotReadable
}

public sealed record Solving(SolvingResult Result, IReadOnlyList<string>? Names = null)
{
    public static implicit operator Solving(SolvingResult result) => new(result);
}
