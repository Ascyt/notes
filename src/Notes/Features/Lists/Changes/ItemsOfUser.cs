using System.Security.Claims;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Editor;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Lists.Changes;

/// <summary>An item as it is now.</summary>
/// <param name="Path">Physical.</param>
/// <param name="IsLive">Whether it is edited live: the text is that of the editors then, which may not be on disk yet.</param>
/// <param name="HasByteOrderMark">Whether the file starts with one, which isn't in the text.</param>
/// <param name="Stamp">How the file was when it was read.</param>
public sealed record ItemText(string Path, string Text, bool IsLive, bool HasByteOrderMark, FileStamp Stamp)
{
    /// <summary>What the file is with another text.</summary>
    public byte[] BytesWith(string text)
        => HasByteOrderMark ? [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text);
}

/// <summary>Finds and reads the items of a list that a user may change.</summary>
public sealed class ItemsOfUser(EntryLocations locations, AccessTree tree, LiveDocuments documents, Config config)
{
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>
    /// The items (physical paths) that the user may open and change, and how many others they know of. What is in those isn't looked at, so that
    /// nothing is said about it.
    /// </summary>
    public (IReadOnlyList<string> Changeable, int Others) In(ClaimsPrincipal user, string physicalDirectory)
    {
        List<string> changeable = [];
        int others = 0;
        foreach (ChildEntry child in locations.ListDirectory(new DirectoryInfo(physicalDirectory), ListOptions))
        {
            if (child.Entry is not FileInfo file || !MarkdownTitles.IsMarkdown(child.Name) || !tree.IsExposed(file.FullName))
                continue;
            if (tree.CanOpen(user, file) && tree.GetAccess(user, file.FullName, isDirectory: false).CanWrite)
                changeable.Add(file.FullName);
            else if (tree.IsKnown(user, file))
                others++;
        }
        return (changeable, others);
    }

    /// <summary>The item as it is now, or null if it is no text (binary, too large, not UTF-8) or is gone.</summary>
    public async Task<ItemText?> ReadAsync(string physicalPath)
    {
        if (await documents.TextOfAsync(physicalPath) is { } live)
            return new ItemText(physicalPath, live, IsLive: true, HasByteOrderMark: false, default);

        FileStamp stamp = FileStamp.Of(physicalPath);
        byte[]? bytes;
        try
        {
            await using FileStream stream = new(physicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bytes = await TextFiles.ReadAtMostAsync(stream, config.Limits.MaxTextBytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        if (bytes is null || bytes.AsSpan().Contains((byte)0))
            return null;
        bool hasByteOrderMark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        return SaveHandler.DecodeOrNull(hasByteOrderMark ? bytes[Encoding.UTF8.Preamble.Length..] : bytes) is { } text
            ? new ItemText(physicalPath, text, IsLive: false, hasByteOrderMark, stamp)
            : null;
    }
}
