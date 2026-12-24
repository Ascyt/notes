using System.Globalization;
using Notes.Features.Media;

namespace Notes.Features.Information;

/// <summary>
/// The dialog with what there is to know about an entry. A site with texts of its own derives from this class and registers it in place of this
/// one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class InformationTexts
{
    public virtual string Title(bool isDirectory) => isDirectory ? "About this directory" : "About this file";
    public virtual string Close => "Close";

    public virtual string Name => "Name";
    public virtual string Path => "Path";
    public virtual string Kind => "Kind";
    public virtual string Size => "Size";
    public virtual string LastChange => "Last changed";
    public virtual string Created => "Made";
    public virtual string Lines => "Lines";
    public virtual string Words => "Words";
    public virtual string Characters => "Characters";
    public virtual string ReadingTime => "Reading time";
    public virtual string Dimensions => "Width and height";
    public virtual string Directories => "Directories in it";
    public virtual string Files => "Files in it";

    /// <summary>Said of every directory, whether something was left out or not: that something was isn't told.</summary>
    public virtual string OnlyWhatCanBeOpened => "Only counts what you can open.";

    public virtual string Number(long number) => number.ToString("N0", CultureInfo.InvariantCulture);
    public virtual string SizeOf(string rounded, long bytes) => bytes < 1024 ? rounded : $"{rounded} ({Number(bytes)} bytes)";
    public virtual string Minutes(int minutes) => minutes == 1 ? "About 1 minute" : $"About {Number(minutes)} minutes";
    public virtual string Pixels(uint width, uint height) => $"{width} × {height} pixels";

    /// <param name="extension">The extension without its dot, "" if it has none.</param>
    /// <param name="isText">Whether the editor can show it.</param>
    public virtual string KindOf(MediaKind media, bool isMarkdown, bool isText, string extension)
    {
        string kind = media switch
        {
            MediaKind.Image => "Image",
            MediaKind.Video => "Video",
            MediaKind.Audio => "Audio",
            MediaKind.Pdf => "PDF",
            _ => isMarkdown ? "Markdown" : isText ? "Text" : "Other (not text)"
        };
        return extension == "" || isMarkdown || media == MediaKind.Pdf ? kind : $"{kind} (.{extension.ToLowerInvariant()})";
    }
}
