using System.Security.Cryptography;
using ImageMagick;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Notes.Features.EntryActions;
using Notes.Features.ImageConversion;

namespace Notes.Features.Media;

/// <summary>
/// Answers <c>?raw</c>: the bytes of a media file, to be shown inline by the file's page. An image the browser can't show is converted
/// into one it can first (see <see cref="ConvertedImageFormats"/>); downloading it still gives the file as it is.
/// Any other file is refused (403, with the reason): sent as what it is, an HTML or SVG file of the entries would be a page of this site, with
/// its scripts, and for what isn't media there is nothing the browser would show better than the file's page (or a download) does.
/// </summary>
public sealed class RawHandler(Config config, MediaTexts texts, ILogger<RawHandler> logger) : IEntryGetAction
{
    public const string RawParameter = "raw";

    public string Parameter => RawParameter;
    public AccessNeeded Needs => AccessNeeded.Readable;

    public Task<IActionResult> GetAsync(EntryRequest request)
        => RawAsync(request.Response, request.PhysicalPath);

    private async Task<IActionResult> RawAsync(HttpResponse response, string physicalPath)
    {
        if (!File.Exists(physicalPath))
            return new NotFoundResult();

        if (ConvertedImageFormats.TryGet(physicalPath, out MagickFormat format))
        {
            // Converting reads all of it into memory first
            if (new FileInfo(physicalPath).Length > config.Limits.MaxConvertedImageBytes)
                return new UnprocessableEntityResult();
            return await ConvertedAsync(response, physicalPath, () => TagOfFile(physicalPath), () => ReadAllBytes(physicalPath), format, logger);
        }

        if (!TryPrepare(response, physicalPath, out string contentType))
            return NotMedia();
        return new PhysicalFileResult(physicalPath, contentType)
        {
            EnableRangeProcessing = true // seeking in videos and audio
        };
    }

    /// <summary>
    /// The same for contents that aren't a file on disk (a file as an earlier state has it). <paramref name="name"/> says what type it is.
    /// </summary>
    public async Task<IActionResult> HandleContentsAsync(HttpResponse response, string name, byte[] contents)
    {
        if (ConvertedImageFormats.TryGet(name, out MagickFormat format))
        {
            if (contents.Length > response.HttpContext.RequestServices.GetRequiredService<Config>().Limits.MaxConvertedImageBytes)
                return new UnprocessableEntityResult();
            return await ConvertedAsync(response, name, () => TagOf(SHA256.HashData(contents)), () => contents, format, response.HttpContext.RequestServices.GetRequiredService<ILogger<RawHandler>>());
        }

        return TryPrepare(response, name, out string contentType)
            ? new FileContentResult(contents, contentType) { EnableRangeProcessing = true }
            : NotMedia();
    }

    /// <summary>
    /// The refusal of a file that isn't media. It has a text, which also keeps the error page away: that one would say that the file may not
    /// be read, which isn't so.
    /// </summary>
    private ContentResult NotMedia()
        => new() { StatusCode = StatusCodes.Status403Forbidden, ContentType = "text/plain; charset=utf-8", Content = texts.NotMedia };

    /// <summary>The type the browser is told, from the name; false for what the browser isn't to show (see <see cref="MediaTypes"/>).</summary>
    private static bool TryPrepare(HttpResponse response, string name, out string contentType)
    {
        if (!MediaTypes.TryGet(name, out contentType, out _))
            return false;

        ForbidSniffing(response);
        return true;
    }

    /// <summary>
    /// The image converted for the browser. Converting takes a while, so the answer is tagged with a hash of the contents it was made from:
    /// the browser asks again with it and gets a 304 without converting while the file is unchanged. Contents that can't be read as the
    /// image their name says answer 422, which the page shows as a file that can't be viewed, as do images too large to be converted.
    /// </summary>
    private static async Task<IActionResult> ConvertedAsync(HttpResponse response, string name, Func<EntityTagHeaderValue> currentTag,
        Func<byte[]> readContents, MagickFormat format, ILogger logger)
    {
        ForbidSniffing(response);

        // (Only worked out for a browser that has the image already)
        IList<EntityTagHeaderValue> known = response.HttpContext.Request.GetTypedHeaders().IfNoneMatch;
        if (known.Count > 0 && currentTag() is var current && known.Any(asked => asked.Compare(current, useStrongComparison: false)))
            return new StatusCodeResult(StatusCodes.Status304NotModified);

        ConvertedImage image;
        byte[] contents;
        try
        {
            (image, contents) = await ImageForBrowser.ConvertAsync(readContents, format, response.HttpContext.RequestAborted);
        }
        catch (MagickException exception)
        {
            logger.LogWarning(exception, "{Name} could not be converted for the browser as {Format}.", name, format);
            return new UnprocessableEntityResult();
        }
        return new FileContentResult(image.Contents, image.ContentType) { EntityTag = TagOf(SHA256.HashData(contents)) };
    }

    private static EntityTagHeaderValue TagOf(byte[] hash) => new('"' + Convert.ToHexString(hash) + '"');

    /// <summary>The tag of the file as it is now, read piece by piece rather than into memory.</summary>
    private static EntityTagHeaderValue TagOfFile(string physicalPath)
    {
        using FileStream stream = Open(physicalPath);
        return TagOf(SHA256.HashData(stream));
    }

    // The browser must not second-guess the type, e.g. by treating a renamed HTML file as a page of this site
    private static void ForbidSniffing(HttpResponse response) => response.Headers.XContentTypeOptions = "nosniff";

    /// <summary>
    /// The whole file, also while something else has it open for writing or replaces it (a save, see <see cref="Editor.SaveHandler"/>).
    /// </summary>
    private static byte[] ReadAllBytes(string physicalPath)
    {
        using FileStream stream = Open(physicalPath);
        using MemoryStream contents = new();
        stream.CopyTo(contents);
        return contents.ToArray();
    }

    private static FileStream Open(string physicalPath)
        => new(physicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
