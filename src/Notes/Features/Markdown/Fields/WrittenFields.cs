using System.Text.RegularExpressions;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.Fields;

/// <summary>A field as it is written in a text.</summary>
/// <param name="Start">Where its line starts.</param>
/// <param name="End">The first character after it, without the line break: for a longer value, after the "::" that ends it.</param>
/// <param name="Value">Its value, which has nothing in it for an empty field.</param>
/// <param name="IsLonger">Whether the value is between the line of the name and one with only "::".</param>
/// <param name="FirstLine">The number of its line, counted from 0.</param>
internal sealed record WrittenField(string Name, int Start, int End, SectionExtent Value, bool IsLonger, int FirstLine, int LastLine)
{
    /// <summary>Whether the value is a file that is put in place (<see cref="MarkdownSource.Values"/>), rather than written there.</summary>
    public bool IsPutIn { get; init; }
}

/// <summary>
/// Which lines of a text are fields (docs/usage/fields.md, How a field is written). Found before the text is parsed, as whether a value is a
/// longer one depends on what comes after it. markdown-folding.ts reads them the same way for the code editor.
/// </summary>
internal sealed partial class WrittenFields
{
    /// <summary>What comes after as many is ordinary text.</summary>
    public const int Most = 1000;

    /// <summary>The most characters a name has.</summary>
    public const int MostInName = 64;

    private const string Separator = "::";

    private readonly Dictionary<int, WrittenField> _byStart = [];
    private readonly HashSet<int> _writtenAsText = [];

    /// <summary>All of them, as they come in the text.</summary>
    public IReadOnlyList<WrittenField> InOrder => [.. _byStart.Values.OrderBy(written => written.Start)];

    /// <summary>Whether a field can have the name.</summary>
    public static bool IsName(string name) => Beginning().Match(name + Separator) is { Success: true, Groups: [_, { Length: 0 }, { } found] } && found.Length == name.Length;

    /// <summary>The field whose line starts there, or null.</summary>
    public WrittenField? At(int lineStart) => _byStart.GetValueOrDefault(lineStart);

    /// <summary>Whether a line starts there that a backslash keeps from being a field.</summary>
    public bool IsWrittenAsText(int lineStart) => _writtenAsText.Contains(lineStart);

    [GeneratedRegex(@"^(\\?)(\p{L}[\p{L}\p{M}\p{Nd}_-]{0,63})::(?=[ \t]|$)")]
    private static partial Regex Beginning();

    /// <param name="putIn">Where files are that are put in place as values (<see cref="MarkdownSource.Values"/>), which have fields of their own.</param>
    public WrittenFields(string text, IReadOnlyList<SectionExtent>? putIn = null)
        => _ = AddLines(text, 0, text.Length, 0, (putIn ?? []).ToDictionary(value => value.Start, value => value.End));

    /// <summary>Finds the fields of the lines from <paramref name="start"/> to <paramref name="end"/>.</summary>
    /// <param name="number">The number of the first line.</param>
    /// <returns>The number of the line after them.</returns>
    private int AddLines(string text, int start, int end, int number, IReadOnlyDictionary<int, int> putIn)
    {
        FencedLines fenced = new();
        WrittenField? open = null; // the last field, as long as it is empty on its line: a "::" ends it
        for (; start < end; number++)
        {
            int length = text.AsSpan(start, end - start).IndexOfAny('\r', '\n');
            int lineEnd = length < 0 ? end : start + length;
            ReadOnlySpan<char> line = text.AsSpan(start, lineEnd - start);
            if (!fenced.Takes(line))
            {
                if (open is not null && line.TrimEnd(" \t").SequenceEqual(Separator))
                {
                    _byStart[open.Start] = LongerOf(open, AfterLineBreak(text, open.End), start, lineEnd, number);
                    open = null;
                }
                else if (FieldIn(text, start, lineEnd, number) is { } field && _byStart.Count < Most)
                {
                    _byStart[start] = field;
                    open = field.Value.Start == field.Value.End ? field : null;
                    if (open is not null && putIn.TryGetValue(AfterLineBreak(text, lineEnd), out int valueEnd))
                    {
                        // (Its lines are looked at by themselves, so nothing in them can end the value)
                        int valueStart = AfterLineBreak(text, lineEnd);
                        number = AddLines(text, valueStart, valueEnd, number + 1, putIn);
                        // (Spaces that were after the reference are after the "::")
                        int rest = text.AsSpan(valueEnd, end - valueEnd).IndexOfAny('\r', '\n');
                        lineEnd = rest < 0 ? end : valueEnd + rest;
                        _byStart[start] = LongerOf(open, valueStart, valueEnd, lineEnd, number) with { IsPutIn = true };
                        open = null;
                    }
                }
            }
            start = AfterLineBreak(text, lineEnd);
        }
        return number;
    }

    /// <param name="valueEnd">Where the line starts that ends the value.</param>
    private static WrittenField LongerOf(WrittenField field, int valueStart, int valueEnd, int end, int lastLine)
        => field with { End = end, Value = new SectionExtent(valueStart, valueEnd), IsLonger = true, LastLine = lastLine };

    private WrittenField? FieldIn(string text, int start, int end, int number)
    {
        if (Beginning().Match(text, start, end - start) is not { Success: true } beginning)
            return null;
        int valueStart = start + beginning.Length;
        ReadOnlySpan<char> rest = text.AsSpan(valueStart, end - valueStart);
        ReadOnlySpan<char> value = rest.Trim(" \t");
        if (!value.IsEmpty && rest[0] != ' ')
            return null;
        if (beginning.Groups[1].Length > 0)
        {
            _ = _writtenAsText.Add(start);
            return null;
        }
        valueStart = value.IsEmpty ? end : valueStart + rest.IndexOfAnyExcept(" \t");
        return new WrittenField(beginning.Groups[2].Value, start, end, new SectionExtent(valueStart, valueStart + value.Length), false, number, number);
    }

    private static int AfterLineBreak(string text, int lineEnd)
        => lineEnd >= text.Length ? text.Length : text.AsSpan(lineEnd).StartsWith("\r\n") ? lineEnd + 2 : lineEnd + 1;
}
