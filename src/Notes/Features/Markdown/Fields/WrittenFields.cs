using System.Text.RegularExpressions;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.Fields;

/// <summary>A field as it is written in a text.</summary>
/// <param name="Start">Where its line starts.</param>
/// <param name="End">The first character after it, without the line break: for a longer value, after the "::" that ends it.</param>
/// <param name="Value">Its value, which has nothing in it for an empty field.</param>
/// <param name="IsLonger">Whether the value is between the line of the name and one with only "::".</param>
/// <param name="FirstLine">The number of its line, counted from 0.</param>
internal sealed record WrittenField(string Name, int Start, int End, SectionExtent Value, bool IsLonger, int FirstLine, int LastLine);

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

    public WrittenFields(string text)
    {
        FencedLines fenced = new();
        WrittenField? open = null; // the last field, as long as it is empty on its line: a "::" ends it
        for (int start = 0, number = 0; start < text.Length; number++)
        {
            int length = text.AsSpan(start).IndexOfAny('\r', '\n');
            int end = length < 0 ? text.Length : start + length;
            ReadOnlySpan<char> line = text.AsSpan(start, end - start);
            if (!fenced.Takes(line))
            {
                if (open is not null && line.TrimEnd(" \t").SequenceEqual(Separator))
                {
                    int valueStart = AfterLineBreak(text, open.End);
                    _byStart[open.Start] = open with { End = end, Value = new SectionExtent(valueStart, start), IsLonger = true, LastLine = number };
                    open = null;
                }
                else if (FieldIn(text, start, end, number) is { } field && _byStart.Count < Most)
                {
                    _byStart[start] = field;
                    open = field.Value.Start == field.Value.End ? field : null;
                }
            }
            start = AfterLineBreak(text, end);
        }
    }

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
