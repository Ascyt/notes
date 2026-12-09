using Notes.Features.Editor.Live;

namespace Notes.Features.Editor;

/// <summary>
/// The version of a text file, for saving without overwriting what someone else saved meanwhile: the hash of its text as the page of the file
/// shows it (decoded as FileView decodes it, line breaks as LF), so that the page can work it out itself for what it saved
/// (<see cref="TextHash"/>, the same in text-operation.ts). A save names the version it was made on (<see cref="Header"/>), and is refused
/// if the file is at another one by then.
/// </summary>
public static class FileVersions
{
    /// <summary>The header of a save that names the version of the text the page had.</summary>
    public const string Header = "X-Notes-Version";

    public static uint Of(string text)
        => TextHash.Of(text.Replace("\r\n", "\n").Replace('\r', '\n'));

    /// <summary>The version of the file on disk, or null if it is no text (binary, larger than <paramref name="maxBytes"/>).</summary>
    public static async Task<uint?> OfFileAsync(string physicalPath, int maxBytes)
        => await ReadTextAsync(physicalPath, maxBytes) is { } text ? Of(text) : null;

    /// <summary>The text of the file as the page of a file reads it (FileView), or null if it is binary or too large.</summary>
    public static async Task<string?> ReadTextAsync(string physicalPath, int maxBytes)
    {
        await using FileStream stream = new(physicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (await TextFiles.LooksBinaryAsync(stream))
            return null;
        stream.Position = 0;
        if (await TextFiles.ReadAtMostAsync(stream, maxBytes) is not { } bytes)
            return null;
        using StreamReader reader = new(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync();
    }

    /// <summary>The version a request names, or null if it names none (or one that is no number).</summary>
    public static uint? OfRequest(HttpRequest request)
        => uint.TryParse(request.Headers[Header].ToString(), out uint version) ? version : null;
}
