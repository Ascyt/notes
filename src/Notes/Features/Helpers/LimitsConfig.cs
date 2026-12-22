using System.Text;

namespace Notes.Features.Helpers;

/// <summary>
/// How large what users send and make may be (<c>Config:Limits</c>, see docs/development/user-input.md). The defaults are far beyond what normal
/// use comes near; they are there so that nothing is unbounded, not to restrict anyone.
/// </summary>
public sealed class LimitsConfig
{
    /// <summary>The largest file that may be uploaded.</summary>
    public long MaxUploadBytes { get; init; } = 64L * 1024 * 1024 * 1024;

    /// <summary>
    /// How many unfinished uploads one user may have at a time (each is a temporary file until it is finished or cleared as stale).
    /// </summary>
    public int MaxUploadsInProgressPerUser { get; init; } = 100;

    /// <summary>
    /// The largest text file that is shown in the editor or rendered, and the largest text that may be saved. A larger file is shown as one that
    /// can't be viewed (it can still be downloaded). Must stay below the server's request body limit (30 MB in Kestrel by default).
    /// </summary>
    public int MaxTextBytes { get; init; } = 16 * 1024 * 1024;

    /// <summary>
    /// The largest markdown file (UTF-8) that is rendered. A larger one is shown as its source, up to <see cref="MaxTextBytes"/>.
    /// </summary>
    public int MaxRenderedMarkdownBytes { get; init; } = 2 * 1024 * 1024;

    /// <summary>
    /// How many markdown files may be put in place inside each other (references of the type <c>inplace</c>). 0 puts none in place.
    /// </summary>
    public int MaxInplaceDepth { get; init; } = 5;

    /// <summary>The longest virtual path (UTF-8 bytes, without the leading <c>/</c>) a new entry may get, so that its address stays usable.</summary>
    public int MaxPathBytes { get; init; } = 2048;

    /// <summary>
    /// The largest image file that is converted for the browser (<c>?raw</c> of HEIC, raw photos, …). Larger ones can still be downloaded.
    /// </summary>
    public int MaxConvertedImageBytes { get; init; } = 256 * 1024 * 1024;

    /// <summary>
    /// The most pixels an image that is converted for the browser may have, so that a small file claiming a huge image can't take up all memory.
    /// </summary>
    public ulong MaxConvertedImagePixels { get; init; } = 200_000_000;

    /// <summary>
    /// How much an uploaded archive that is unzipped may hold, unzipped (what is written counts, not what the archive claims): an archive of a
    /// few kilobytes can unzip to more than the disk has.
    /// </summary>
    public long MaxUnzippedBytes { get; init; } = 64L * 1024 * 1024 * 1024;

    /// <summary>How many entries an uploaded archive that is unzipped may have.</summary>
    public int MaxUnzippedEntries { get; init; } = 100_000;

    /// <summary>Whether a new entry at the virtual path would break <see cref="MaxPathBytes"/>.</summary>
    public bool IsTooLong(string virtualPath)
        => Encoding.UTF8.GetByteCount(virtualPath) > MaxPathBytes;


    /// <summary>Stops the app from starting with a limit that makes no sense (zero, negative, or above what the server can take).</summary>
    public void Check()
    {
        if (MaxUploadBytes <= 0 || MaxUploadsInProgressPerUser <= 0 || MaxTextBytes <= 0 || MaxRenderedMarkdownBytes <= 0 || MaxPathBytes <= 0 || MaxConvertedImageBytes <= 0
            || MaxConvertedImagePixels == 0 || MaxUnzippedBytes <= 0 || MaxUnzippedEntries <= 0)
            throw new InvalidOperationException("Every value of Config:Limits but MaxInplaceDepth must be greater than zero.");
        if (MaxInplaceDepth < 0)
            throw new InvalidOperationException("Config:Limits:MaxInplaceDepth must be 0 (nothing is put in place) or more.");
        if (MaxPathBytes < NewNames.MaxNameBytes)
            throw new InvalidOperationException($"Config:Limits:MaxPathBytes must be at least {NewNames.MaxNameBytes}, the longest name.");
    }
}
