namespace Notes.Features.Components.Transfer;

public enum TransferKind
{
    Copy,
    Move,
    /// <summary>
    /// Not a transfer as such, but the same transaction without a target: everything goes into the staging folder, which is then deleted.
    /// </summary>
    Delete
}

/// <summary>The outcome of a transfer. A failure leaves everything exactly as it was.</summary>
/// <param name="StatusCode">HTTP status to answer with.</param>
/// <param name="Message">What went wrong, for the user; empty on success.</param>
/// <param name="LeftOutUnreadable">After a successful copy: whether entries the user may not read were left out.</param>
public sealed record TransferResult(int StatusCode, string Message, bool LeftOutUnreadable = false)
{
    /// <summary>
    /// The password to ask for, when an encrypted archived folder couldn't be zipped or read for a move or delete as the app doesn't know it
    /// now: the request is answered with the password prompt, and sent again.
    /// </summary>
    public ZippedFolders.ArchivePasswordNeededException? PasswordNeeded { get; init; }

    /// <summary>Why it failed, for the toast of the operation (the user who asked for it is told with <see cref="Message"/>).</summary>
    public Operations.OperationReason FailedAs { get; init; } = Operations.OperationReason.ToldElsewhere;

    /// <summary>Whether it was cancelled (or the app stops): nothing changed.</summary>
    public bool IsCancelled { get; init; }

    public bool IsSuccess => StatusCode == StatusCodes.Status200OK;

    public static TransferResult Success { get; } = new(StatusCodes.Status200OK, "");
}

/// <summary>A top-level entry to transfer.</summary>
/// <param name="Source">Physical path of the entry.</param>
/// <param name="Name">Name the entry has in the target directory (same as its own).</param>
public sealed record TransferItem(string Source, string Name, bool IsDirectory)
{
    /// <summary>
    /// For a copy of a directory: exactly what inside it is copied, each directory before what is in it. Entries the user may not read are
    /// not part of it (nor what is in them), and neither is anything that appeared after the permissions were checked.
    /// </summary>
    public IReadOnlyList<InsideEntry> Contents { get; init; } = [];

    /// <summary>
    /// For a move of a directory: what inside it the user doesn't know of (it isn't listed for them), by relative path (see
    /// <see cref="InsideEntry.RelativePath"/>). It stays where it is, with the configurations of the directories it is in, which stay
    /// behind for it.
    /// </summary>
    public IReadOnlyList<string> StaysBehind { get; init; } = [];
}

/// <summary>An entry inside a directory that is copied.</summary>
/// <param name="Path">Its physical path.</param>
/// <param name="RelativePath">Where it is in the directory, by the names of the entries (see
/// <see cref="Notes.Features.Auth.WalkedEntry.RelativePath"/>).</param>
public sealed record InsideEntry(string Path, string RelativePath, bool IsDirectory);

/// <summary>What the <see cref="TransferPlanner"/> found is to be done.</summary>
/// <param name="LeftOutUnreadable">Whether a copy leaves out entries that the user may not read.</param>
public sealed record TransferPlan(List<TransferItem> Items, bool LeftOutUnreadable);

/// <summary>Ends a transfer early, with this result.</summary>
/// <param name="keepsStaging">Whether the staging folder must survive because it holds something that exists nowhere else.</param>
public sealed class TransferException(int statusCode, string message, bool keepsStaging = false) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public bool KeepsStaging { get; } = keepsStaging;
}

/// <summary>
/// Comparing physical paths the way the app does: case-insensitively, ignoring a trailing separator. (Whether one is inside another is for
/// <see cref="Notes.Features.Bridges.EntryLocations.IsSameOrInside"/>, as a bridge isn't inside its directory on disk.)
/// </summary>
public static class TransferPaths
{
    public static bool IsSame(string a, string b)
        => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}
