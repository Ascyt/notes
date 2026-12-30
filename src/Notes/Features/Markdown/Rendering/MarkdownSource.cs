using Notes.Features.Keywords;

namespace Notes.Features.Markdown.Rendering;

/// <summary>A file that a text (or a part of it) is from.</summary>
/// <param name="Directory">The virtual path of its directory ("" for the root), which the paths in it lead from.</param>
/// <param name="Address">Its address, or null for the file the page is of.</param>
/// <param name="Path">Its virtual path, or null where it isn't known.</param>
public sealed record SourceFile(string Directory, string? Address, string? Path = null);

/// <summary>A part of a text that is from one file, up to where the next part starts.</summary>
/// <param name="Start">Where it starts in the whole text.</param>
/// <param name="Line">Where that is in the file: the line and the column, both counted from 1.</param>
public sealed record SourcePart(int Start, SourceFile File, int Line, int Column);

/// <summary>A place in a file, its line and column counted from 1.</summary>
public sealed record SourcePlace(SourceFile File, int Line, int Column);

/// <summary>What is put in place with a color of its own (<c>inplaceColor</c>).</summary>
public sealed record ColoredExtent(SectionExtent Extent, KeywordColor Color);

/// <summary>
/// A text that is rendered, and which files it is from: more than one once others are put in place in it
/// (<see cref="References.InplaceFiles"/>).
/// </summary>
/// <param name="values">Files that were put in place as the values of fields, in order (<see cref="Values"/>).</param>
/// <param name="colors">What was put in place with a color.</param>
public sealed class MarkdownSource(string text, IReadOnlyList<SourcePart> parts, IReadOnlyList<SectionExtent>? values = null,
    IReadOnlyList<ColoredExtent>? colors = null)
{
    // The editors count line breaks like this too (\r\n, \r and \n alike), so the position is the same in both
    private readonly Lazy<List<int>> _lineStarts = new(() => LineStarts(text));

    /// <summary>A text that is all from the file of the page.</summary>
    public MarkdownSource(string text, string directory = "") : this(text, new SourceFile(directory, null))
    {
    }

    /// <summary>A text that is all from the file.</summary>
    public MarkdownSource(string text, SourceFile file) : this(text, [new SourcePart(0, file, 1, 1)])
    {
    }

    public string Text => text;

    /// <summary>In order; the first one starts at 0.</summary>
    public IReadOnlyList<SourcePart> Parts => parts;

    /// <summary>
    /// Where the files are that are put in place as the values of fields: each from the line after the name up to the <c>::</c> that ends it. They
    /// may have fields of their own, which would end a value that is written in a file.
    /// </summary>
    public IReadOnlyList<SectionExtent> Values { get; } = values ?? [];

    public IReadOnlyList<ColoredExtent> Colors { get; } = colors ?? [];

    /// <summary>The part the place in the text is in.</summary>
    public SourcePart PartAt(int position)
    {
        int low = 0, high = parts.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (parts[middle].Start > position)
                high = middle - 1;
            else
                low = middle;
        }
        return parts[low];
    }

    /// <summary>Where the place in the text is written.</summary>
    public SourcePlace PlaceOf(int position)
    {
        SourcePart part = PartAt(position);
        int line = LineAt(position), firstLine = LineAt(part.Start);
        // (Lines are the same in the whole text and in the file; only the first one may start elsewhere)
        return line == firstLine
            ? new SourcePlace(part.File, part.Line, part.Column + position - part.Start)
            : new SourcePlace(part.File, part.Line + line - firstLine, position - _lineStarts.Value[line] + 1);
    }

    private int LineAt(int position)
    {
        int line = _lineStarts.Value.BinarySearch(position);
        return line < 0 ? ~line - 1 : line;
    }

    private static List<int> LineStarts(string text)
    {
        List<int> starts = [0];
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                i++;
            if (text[i] is '\r' or '\n')
                starts.Add(i + 1);
        }
        return starts;
    }
}
