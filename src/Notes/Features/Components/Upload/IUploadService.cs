using Notes.Features.Auth;
using Notes.Features.Helpers;

namespace Notes.Features.Components.Upload;

public interface IUploadService
{
    /// <summary>
    /// Starts an upload for the user and returns its id, which only that user can continue. Its parts are collected on the disk of
    /// <paramref name="physicalDirectory"/>, the directory it goes into. Throws an <see cref="UploadRefusedException"/> if the user has as many
    /// unfinished uploads as they may have (<see cref="LimitsConfig.MaxUploadsInProgressPerUser"/>).
    /// </summary>
    string StartUpload(string userId, string physicalDirectory);

    /// <summary>
    /// Writes one part of the user's upload. A part sent again changes nothing of what is there, and ends one that is still being written, which
    /// is refused then (<see cref="UploadRefusedException"/>). The last one puts the file in place, which goes on after the request if it takes
    /// longer than <see cref="UploadService.AnswersAfter"/>. Once that began, nothing is written any more: every part is answered with how it
    /// ends.
    /// </summary>
    /// <remarks>
    /// What breaks the limits (<see cref="LimitsConfig.MaxUploadBytes"/>, the length of the name and path the file gets) or isn't allowed
    /// (<see cref="UploadTarget.MayCreate"/>, <see cref="UploadTarget.MayEnter"/>) discards the upload, and throws an
    /// <see cref="UploadRefusedException"/> or an <see cref="AccessDeniedException"/>.
    /// </remarks>
    Task<UploadStanding> ReceivePartAsync(string userId, Guid uploadId, UploadTarget target, UploadPart part);

    /// <summary>
    /// How far the user's upload got. While it is put in place, waits for that as long as <see cref="ReceivePartAsync"/> does; if it was refused,
    /// throws what that threw.
    /// </summary>
    Task<UploadStanding> GetStandingAsync(string userId, Guid uploadId);

    /// <inheritdoc cref="UploadPlacer.TargetDirectory"/>
    string TargetDirectory(string physicalDirectory, IReadOnlyList<string> folders);

    /// <summary>Discards what has been uploaded so far for the user's <paramref name="uploadId"/>.</summary>
    Task AbortUploadAsync(string userId, Guid uploadId);

    /// <summary>
    /// Deletes unfinished uploads of all users that were last written to more than <paramref name="maxAge"/> ago and returns how many. What is
    /// being written or put in place is kept.
    /// </summary>
    int DeleteStaleUploads(TimeSpan maxAge);
}
