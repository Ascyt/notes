using System.Globalization;
using System.Security.Claims;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Information;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Listing;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Markdown.References;

/// <summary>
/// What a reference shows of its entry in place of what is written: the value of a field (<c>@johndoe#phone</c>), or something about the entry
/// (<c>@johndoe$title</c>). As plain text of one line.
/// </summary>
/// <remarks>Asks no permissions: only to be asked about an entry that the reader may open.</remarks>
public sealed class ReferenceValues(ListingArranger listing, MarkdownFileIndex files, ListDefinitionStore lists, EntryLocations locations, TimeProvider time)
{
    /// <summary>As long as a title may be. (A text can have very many references to the same value.)</summary>
    public const int MostCharacters = 255;

    /// <summary>The value, or null if there is none that fits into a line.</summary>
    /// <param name="virtualPath">The path of the entry ("" for the root).</param>
    /// <param name="own">What the file has in it now, for a reference in itself; null for what it was saved with.</param>
    public string? ValueOf(ClaimsPrincipal reader, FileSystemInfo entry, string virtualPath, ReferencedPart part, FileParts? own = null)
    {
        string? value = part.Variable is { } variable ? ValueOf(reader, entry, virtualPath, variable, own?.Text)
            : EntryReference.SectionOf(part.Fragment) is { } section && entry is FileInfo && MarkdownTitles.IsMarkdown(entry.Name)
                ? FieldValueOf(own?.Fields ?? files.FieldsOf(entry.FullName) ?? [], entry.FullName, section) : null;
        return value is null or "" || value.Length > MostCharacters ? null : value;
    }

    private string? ValueOf(ClaimsPrincipal reader, FileSystemInfo entry, string virtualPath, string variable, string? text)
    {
        int nameStart = virtualPath.LastIndexOf('/') + 1;
        string name = virtualPath[nameStart..];
        return variable switch
        {
            ReferenceVariables.Title => listing.LookOf(reader, entry.FullName, entry is DirectoryInfo, canRead: true, text).Title ?? name,
            ReferenceVariables.Name => entry is FileInfo && Path.GetFileNameWithoutExtension(name) is { Length: > 0 } withoutExtension ? withoutExtension : name,
            ReferenceVariables.FileName => name,
            ReferenceVariables.Path => "/" + virtualPath,
            ReferenceVariables.Directory => virtualPath == "" ? null : "/" + virtualPath[..Math.Max(0, nameStart - 1)],
            ReferenceVariables.Modified => DayOf(entry.LastWriteTimeUtc),
            ReferenceVariables.Created => locations.MadeAt(entry) is { } made ? DayOf(made) : null,
            ReferenceVariables.Size => entry is FileInfo file ? ByteSizes.Format(file.Length) : null,
            _ => null
        };
    }

    private string DayOf(DateTime utc)
        => TimeZoneInfo.ConvertTimeFromUtc(utc, time.LocalTimeZone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The values of the field, with commas between them; null if one doesn't fit into a line, or the file has no such field.</summary>
    /// <param name="section">The name of the section that the field is.</param>
    private string? FieldValueOf(IReadOnlyList<FieldValue> fields, string physicalPath, string section)
    {
        List<string> values = [];
        foreach (FieldValue value in fields)
        {
            if (value.IsEmpty || value.Name.ToLowerInvariant() != section)
                continue;
            if (value.IsCut || value.Text.AsSpan().ContainsAny('\r', '\n'))
                return null;
            ListField? field = lists.ForItem(physicalPath)?.Find(value.Name);
            values.Add(field?.DisplayOf(value) is null or ValueDisplay.Markdown ? PlainText.OfLine(value.Text) : value.Text);
        }
        return values.Count == 0 ? null : string.Join(", ", values);
    }
}
