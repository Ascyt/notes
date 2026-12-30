using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Components.Upload;

public class _Upload : PageModel
{
    /// <summary>The styles and the script of uploading, by their paths in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Components/Upload/_Upload.css";
    public const string Script = "Features/Components/Upload/_Upload.js";

    /// <summary>Sending a file in chunks, which uploading shares with the media of the editor (InsertMedia).</summary>
    public const string ChunksScript = "Features/Components/Upload/upload-chunks.js";

    /// <summary>The files of what was picked or dropped, the list of the dialog, and sending them all in their order.</summary>
    public static readonly IReadOnlyList<string> PartScripts =
    [
        "Features/Components/Upload/upload-files.js", "Features/Components/Upload/upload-archives.js", "Features/Components/Upload/upload-list.js", "Features/Components/Upload/upload-queue.js"
    ];

    /// <summary>
    /// What is left out of an uploaded directory: the names of files the app keeps for itself, none of which can be uploaded (small letters,
    /// separated by <c>/</c>).
    /// </summary>
    public static string LeftOutNames { get; } = string.Join('/',
        [PathService.ReservedName, .. OwnFile.Names, .. ArchivedFolder.ArchiveFileNames]).ToLowerInvariant();

    /// <summary>All of the app's own files, for the script to go by where it can't find out which are in an archive (separated by <c>/</c>).</summary>
    public static string OwnFileNames { get; } = string.Join('/', OwnFile.Names);

    /// <summary>The upload that is under way, kept in the browser's storage to be continued (on every page, see _UploadResume.cshtml).</summary>
    public const string OperationScript = "Features/Components/Upload/upload-operation.js";

    /// <summary>
    /// Size of the pieces large files are uploaded in. Must stay below the server's request body limit (30 MB in Kestrel by default).
    /// </summary>
    public int ChunkSize { get; init; } = 8 * 1024 * 1024;

    /// <summary>Why nothing can be uploaded here, or null if it can. Files dropped on the page then only get this as a message.</summary>
    public string? DisabledReason { get; init; }
}
