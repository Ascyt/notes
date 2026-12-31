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

/// <summary>What a reference shows of its entry, as it is written there: it may have references of its own.</summary>
/// <param name="PhysicalPath">The file it is in.</param>
/// <param name="Field">The name of the field, or null for the title.</param>
/// <param name="Texts">The Markdown of each value, a single line.</param>
/// <param name="FieldsOfFile">All fields of the file, which the value may mention.</param>
public sealed record WrittenValue(string PhysicalPath, string? Field, IReadOnlyList<string> Texts, Func<IReadOnlyList<FieldValue>> FieldsOfFile);

/// <summary>What a reference shows of its entry.</summary>
/// <param name="Text">The plain text of it, with the references in it as they are written, or null for nothing that fits into a line.</param>
/// <param name="Written">What that is made of, or null for what can't have a reference in it.</param>
public readonly record struct ReferenceValue(string? Text, WrittenValue? Written = null);

/// <summary>
/// What a reference shows of its entry in place of what is written: the value of a field (<c>@johndoe#phone</c>), or something about the entry
/// (<c>@johndoe$title</c>). As plain text of one line.
/// </summary>
/// <remarks>Asks no permissions: only to be asked about an entry that the reader may open.</remarks>
public sealed class ReferenceValues(ListingArranger listing, MarkdownFileIndex files, ListDefinitionStore lists, EntryLocations locations, TimeProvider time)
{
    /// <summary>As long as a title may be. (A text can have very many references to the same value.)</summary>
    public const int MostCharacters = 255;

    /// <summary>What is between several values of a field.</summary>
    public const string Between = ", ";

    /// <summary>The value, if there is one that fits into a line.</summary>
    /// <param name="virtualPath">The path of the entry ("" for the root).</param>
    /// <param name="own">What the file has in it now, for a reference in itself; null for what it was saved with.</param>
    public ReferenceValue ValueOf(ClaimsPrincipal reader, FileSystemInfo entry, string virtualPath, ReferencedPart part, FileParts? own = null)
    {
        IReadOnlyList<FieldValue> FieldsOfFile() => own?.Fields ?? files.FieldsOf(entry.FullName) ?? [];
        ReferenceValue value = part.Variable is { } variable
            ? ValueOf(reader, entry, virtualPath, variable, own?.Text) is var text && variable == ReferenceVariables.Title
                ? new ReferenceValue(text, WrittenTitleOf(entry, text, own?.Text, FieldsOfFile)) : new ReferenceValue(text)
            : EntryReference.SectionOf(part.Fragment) is { } section && entry is FileInfo && MarkdownTitles.IsMarkdown(entry.Name)
                ? FieldValueOf(FieldsOfFile, entry.FullName, section) : default;
        return value with { Text = IfFits(value.Text) };
    }

    /// <summary>The text, or null if it is nothing or more than is shown of a value.</summary>
    public static string? IfFits(string? text) => text is null or "" || text.Length > MostCharacters ? null : text;

    /// <summary>How the title is written that the entry is shown by, or null if that isn't the one in the file.</summary>
    /// <param name="text">The text the file has now, or null for the title it was saved with.</param>
    public WrittenValue? WrittenTitleOf(FileSystemInfo entry, string? shown, string? text = null, Func<IReadOnlyList<FieldValue>>? fieldsOfFile = null)
        => entry is FileInfo && MarkdownTitles.IsMarkdown(entry.Name)
            && (text is null ? files.WrittenTitleOf(entry.FullName) : MarkdownTitles.Read(text)) is { Written: { } written } title && title.Text == shown
                ? new WrittenValue(entry.FullName, null, [written], fieldsOfFile ?? (() => files.FieldsOf(entry.FullName) ?? [])) : null;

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

    /// <summary>The values of the field, with commas between them; nothing if one doesn't fit into a line, or the file has no such field.</summary>
    /// <param name="section">The name of the section that the field is.</param>
    private ReferenceValue FieldValueOf(Func<IReadOnlyList<FieldValue>> fieldsOfFile, string physicalPath, string section)
    {
        List<string> values = [];
        List<FieldValue> written = [];
        foreach (FieldValue value in fieldsOfFile())
        {
            if (value.IsEmpty || value.Name.ToLowerInvariant() != section)
                continue;
            if (value.IsCut || value.Text.AsSpan().ContainsAny('\r', '\n'))
                return default;
            written.Add(value);
            ListField? field = lists.ForItem(physicalPath)?.Find(value.Name);
            values.Add(field?.DisplayOf(value) is null or ValueDisplay.Markdown ? PlainText.OfLine(value.Text) : value.Text);
        }
        return values.Count == 0 ? default
            : new ReferenceValue(string.Join(Between, values), new WrittenValue(physicalPath, written[0].Name, [.. written.Select(value => value.Text)], fieldsOfFile));
    }
}
