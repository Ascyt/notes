using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Listing;
using Notes.Features.Media;

namespace Notes.Pages.Browse;

/// <summary>The media next to one in its directory: the addresses of the one before and after it in the grid, null at either end.</summary>
public sealed record MediaNeighbours(string? Previous, string? Next)
{
    public static readonly MediaNeighbours None = new(null, null);
}

/// <summary>
/// The files a listing shows as tiles (images, videos and audio) in a grid of their own, instead of among the other files, and the way from one to
/// the next, in the order of the listing (the pinned first, see <see cref="ListingArranger"/>).
/// </summary>
public static class MediaEntries
{
    public static bool IsMedia(string name)
        => MediaTypes.KindOf(name) is MediaKind.Image or MediaKind.Video or MediaKind.Audio;

    /// <summary>
    /// The icon of a file of that kind (Font Awesome classes): the breadcrumb's, and a tile's while its picture loads or where it has none.
    /// </summary>
    public static string IconOf(MediaKind kind) => kind switch
    {
        MediaKind.Image => "fa-regular fa-file-image",
        MediaKind.Video => "fa-regular fa-file-video",
        MediaKind.Audio => "fa-regular fa-file-audio",
        _ => "fa-regular fa-file"
    };

    /// <summary>
    /// The neighbours of the file named <paramref name="name"/> among the media of its directory that can be opened (<paramref
    /// name="openableMedia"/>, as name and address, in the order of the listing). A file that isn't among them has none.
    /// </summary>
    public static MediaNeighbours NeighboursOf(string name, IEnumerable<(string Name, string Address)> openableMedia)
    {
        (string Name, string Address)[] ordered = [.. openableMedia];
        int index = Array.FindIndex(ordered, media => string.Equals(media.Name, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return MediaNeighbours.None;
        return new MediaNeighbours(index > 0 ? ordered[index - 1].Address : null, index < ordered.Length - 1 ? ordered[index + 1].Address : null);
    }

    /// <summary>
    /// The neighbours of a media file as its directory is now, among those the user may open and that are listed for them (as the grid of the
    /// directory has them). One that isn't listed has none.
    /// </summary>
    public static MediaNeighbours NeighboursNow(ClaimsPrincipal user, string physicalPath, EntryLocations locations, AccessTree tree,
        IPathService path, ListingArranger arranger)
    {
        string name = locations.NameOf(physicalPath);
        if (!IsMedia(name) || Path.GetDirectoryName(physicalPath) is not { } directory)
            return MediaNeighbours.None;

        // (All of them may be read, so each is ordered by what the order says)
        var openable = locations.ListDirectory(new DirectoryInfo(directory), ListOptions)
            .Where(child => child.Entry is FileInfo && IsMedia(child.Name)
                && tree.GetAccess(user, child.Entry.FullName, isDirectory: false) is { CanRead: true, Listed: true })
            .Select(child => (Child: child, Look: arranger.LookOf(user, child.Entry.FullName, isDirectory: false, canRead: true)));
        IEnumerable<(string, string)> ordered = ListingArranger.PinnedFirst(openable, media => media.Look.Pinned,
                media => new OrderedEntry(media.Child.Name, media.Look.DisplayName ?? media.Child.Name, IsDirectory: false, CanRead: true,
                    media.Child.Entry),
                arranger.OrderOf(user, directory))
            .Select(media => (media.Child.Name, VirtualPaths.ToAddress(path.ToVirtualPath(media.Child.Entry.FullName))));
        return NeighboursOf(name, ordered);
    }

    /// <summary>Hidden and system entries are entries like any other (as in the listing).</summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
}
