using System.Security.Claims;
using Notes.Features.Markdown.References;

namespace Notes.Features.Markdown.Titles;

/// <summary>
/// The titles of files with what the references in them show to who looks (docs/preferences/listing.md, Titles), for everything that shows entries
/// by their titles: <see cref="Listing.ListingArranger"/> knows them only as they are written.
/// </summary>
/// <remarks>
/// Asked in the request of the user, and only about files they may open. Most titles have no references, and cost no look at the disk.
/// </remarks>
public sealed class ShownTitles(ReferenceValues values, MarkdownPreviews previews)
{
    /// <summary>The entries with their titles as they are shown. Those without a title, or with one that was set, stay as they are.</summary>
    /// <param name="pathOf">The file or directory (physical path).</param>
    /// <param name="titleOf">The title as it is written, or null.</param>
    /// <param name="with">The entry with another title.</param>
    public async Task<IReadOnlyList<T>> InAsync<T>(IReadOnlyList<T> entries, ClaimsPrincipal user, Func<T, string> pathOf, Func<T, string?> titleOf,
        Func<T, string, T> with)
    {
        List<(int Index, string Title, WrittenValue Written)> found = [];
        for (int i = 0; i < entries.Count; i++)
            if (titleOf(entries[i]) is { } title && values.WrittenTitleOf(new FileInfo(pathOf(entries[i])), title) is { } written)
                found.Add((i, title, written));
        if (found.Count == 0)
            return entries;

        IReadOnlyList<string> shown = await previews.TitlesAsync([.. found.Select(title => (title.Title, title.Written))], user);
        T[] all = [.. entries];
        foreach (((int index, _, _), string title) in found.Zip(shown))
            all[index] = with(all[index], title);
        return all;
    }

    /// <summary>The title of one file.</summary>
    public async Task<string?> OfAsync(string physicalPath, string? title, ClaimsPrincipal user)
        => (await InAsync([title], user, _ => physicalPath, written => written, (_, shown) => shown))[0];
}
