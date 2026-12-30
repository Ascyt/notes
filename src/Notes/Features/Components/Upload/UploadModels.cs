using Notes.Features.Auth;

namespace Notes.Features.Components.Upload;

/// <summary>Where an uploaded file goes, and what its user may do there.</summary>
/// <param name="PhysicalDirectory">The directory it is uploaded into.</param>
/// <param name="Folders">
/// The folders inside that directory it goes into (none: right into it). Those that aren't there are made when the whole file has arrived.
/// </param>
/// <param name="Name">The name it is to get; "name (n).ext" if that is taken.</param>
/// <param name="MayCreate">Asked for every physical path that is about to be made: the folders, and the file by the name it gets.</param>
/// <param name="MayEnter">Asked for every folder that is there already.</param>
public sealed record UploadTarget(string PhysicalDirectory, IReadOnlyList<string> Folders, string Name, Func<string, bool> MayCreate,
    Func<string, bool> MayEnter)
{
    /// <summary>
    /// A .zip or .7z gets an entry in the configuration that says it is to be unzipped, in the same step that puts it in place.
    /// </summary>
    public bool UnzipAfterwards { get; init; }

    /// <summary>
    /// Told the physical path of the file when it is there, right before its entry says that it is to be unzipped, which has that begin: for
    /// what has to be known by then.
    /// </summary>
    public Action<string>? BeforeUnzipping { get; init; }

    /// <summary>
    /// Begins the work of putting it in place, which may go on after the request: what the request may do has to be carried along (its unlocked
    /// passwords). Disposed when the work is done.
    /// </summary>
    public Func<IDisposable>? CarryRequest { get; init; }

    /// <summary>Told the physical path of the file once it is in place.</summary>
    public Action<string>? WhenPlaced { get; init; }
}

/// <summary>One part of a file.</summary>
/// <param name="FileSize">How large the whole file is, if the last part says so: with less than that there, it isn't finished.</param>
public sealed record UploadPart(long Offset, bool IsLast, Stream Body, long? FileSize = null);

public enum UploadStage
{
    /// <summary>There is no such upload (any more), or the part leaves a gap after what there is of it.</summary>
    Gone,

    /// <summary>Parts are missing.</summary>
    Receiving,

    /// <summary>All of it is there, and it is being put in place.</summary>
    Placing,

    Finished
}

/// <summary>How far an upload got.</summary>
/// <param name="Received">How many bytes of the file are there, from its start.</param>
/// <param name="VirtualPath">The path the file got, once it is finished.</param>
public sealed record UploadStanding(UploadStage Stage, long Received = 0, string? VirtualPath = null);

/// <summary>Why an upload can't go on, with the status and the message for the user.</summary>
public sealed class UploadRefusedException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    /// <summary>Whether it ends the upload: refused, by the limits or the permissions. Anything else may work the next time.</summary>
    public static bool IsRefusal(Exception e) => e is UploadRefusedException or AccessDeniedException;
}
