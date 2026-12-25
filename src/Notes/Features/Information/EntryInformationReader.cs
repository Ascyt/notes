using System.Security.Claims;
using System.Text;
using ImageMagick;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Editor;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.ImageConversion;
using Notes.Features.Markdown;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.OwnFiles;

namespace Notes.Features.Information;

/// <summary>
/// Finds out what there is to know about an entry that the user may open (docs/usage/information.md), as it is on the disk. What takes reading
/// the contents has the same limits as showing them.
/// </summary>
public sealed class EntryInformationReader(Config config, AccessTree tree, EntryLocations locations, MarkdownPreviews previews,
    ILogger<EntryInformationReader> logger)
{
    /// <summary>Hidden and system entries are entries like any other (as in the listing).</summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    public async Task<_InformationModal?> ReadAsync(EntryRequest request)
    {
        string path = request.PhysicalPath;
        if (Directory.Exists(path))
            return OfDirectory(request.User, new DirectoryInfo(path));
        FileInfo file = new(path);
        return file.Exists ? await OfFileAsync(request, file) : null;
    }

    private _InformationModal OfDirectory(ClaimsPrincipal user, DirectoryInfo directory)
    {
        // Every entry asks about the same folders: read their configuration once, not once per entry
        using IDisposable scope = ConfigReadScope.Begin();
        int directories = 0, files = 0;
        foreach (ChildEntry child in locations.ListDirectory(directory, ListOptions))
        {
            bool isDirectory = child.Entry is DirectoryInfo;
            // (The app's own data and the files with the settings are no entries, as in the listing)
            if (isDirectory ? child.Name == PathService.ReservedName : OwnFile.IsOwnFile(child.Name))
                continue;
            if (!tree.IsExposed(child.Entry.FullName) || !tree.GoesIntoCopies(user, tree.GetAccess(user, child.Entry.FullName, isDirectory)))
                continue;
            if (isDirectory)
                directories++;
            else
                files++;
        }
        return Basics(directory) with { IsDirectory = true, Directories = directories, Files = files };
    }

    private async Task<_InformationModal> OfFileAsync(EntryRequest request, FileInfo file)
    {
        MediaKind media = MediaTypes.KindOf(file.FullName);
        _InformationModal information = Basics(file) with
        {
            Media = media,
            IsMarkdown = MarkdownTitles.IsMarkdown(file.Name),
            Extension = file.Extension.TrimStart('.'),
            Size = file.Length
        };
        if (media == MediaKind.Image)
            return information with { Dimensions = await DimensionsOfAsync(file, request.Context.RequestAborted) };
        if (media != MediaKind.None)
            return information;

        // (It may be saved, and replaced by that, meanwhile)
        await using FileStream stream = new(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (await TextFiles.LooksBinaryAsync(stream))
            return information with { IsMarkdown = false };
        information = information with { IsText = true };
        stream.Position = 0;
        if (await TextFiles.ReadAtMostAsync(stream, config.Limits.MaxTextBytes) is not { } bytes)
            return information;

        using StreamReader reader = new(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string text = await reader.ReadToEndAsync();
        return information with
        {
            Text = TextCounts.Of(text),
            // (Most often already rendered for the page that asks)
            ReadingMinutes = information.IsMarkdown
                ? TextCounts.ReadingMinutesOf((await previews.RenderAsync(text,
                    new MarkdownPage(file.FullName, request.User, request.Request.Host.Host))).Html)
                : null
        };
    }

    private _InformationModal Basics(FileSystemInfo entry)
    {
        string virtualPath = locations.ToVirtualPath(entry.FullName);
        return new _InformationModal
        {
            Name = virtualPath is "" or "." ? null : locations.NameOf(entry.FullName),
            Path = virtualPath is "" or "." ? "/" : "/" + virtualPath,
            LastChange = entry.LastWriteTimeUtc,
            Created = KnowsWhenMade(entry) ? entry.CreationTimeUtc : null
        };
    }

    /// <summary>
    /// Whether the disk knows when the entry was made. Saving puts a new file in place of the old one, which only on Windows keeps the time of
    /// that; and what is in an unzipped archive was made there when it was unzipped.
    /// </summary>
    private bool KnowsWhenMade(FileSystemInfo entry)
        => (OperatingSystem.IsWindows() || entry is DirectoryInfo) && locations.LocationOf(entry.FullName)?.IsArchive != true;

    private async Task<ImageDimensions?> DimensionsOfAsync(FileInfo file, CancellationToken cancellation)
    {
        if (!ConvertedImageFormats.TryGetForThumbnail(file.Name, out MagickFormat format) || file.Length > config.Limits.MaxConvertedImageBytes)
            return null;
        try
        {
            return await ImageForBrowser.DimensionsAsync(file.FullName, format, cancellation);
        }
        catch (MagickException exception)
        {
            logger.LogInformation(exception, "The width and height of {Name} could not be read as {Format}.", file.Name, format);
            return null;
        }
    }
}
