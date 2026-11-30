using System.Text;

namespace Notes.Features.Editor.Live;

/// <summary>
/// The text of a file edited live (<see cref="LiveDocument"/>), by line (line number → line, without its line break), so that a change within
/// lines only rewrites those lines, not the whole text. A change that adds or removes lines is not made in place: the whole text is made anew
/// (<see cref="TryApplyWithinLines"/> says so), and the document is written right away then.
/// </summary>
public sealed class LiveText
{
    private readonly Dictionary<int, string> _lines = [];

    /// <summary>Where each line starts in the whole text (UTF-16 units): to find the lines a change touches.</summary>
    private readonly List<int> _starts = [];

    public LiveText(string text) => Reset(text);

    /// <summary>Of the whole text, line breaks included (UTF-16 units).</summary>
    public int Length { get; private set; }

    public int LineCount => _starts.Count;

    /// <summary>The size of the whole text as UTF-8.</summary>
    public long Utf8Bytes { get; private set; }

    /// <summary>Makes it anew from the whole text: one pass through all of it.</summary>
    public void Reset(string text)
    {
        _lines.Clear();
        _starts.Clear();
        string[] lines = text.Split('\n');
        int start = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            _lines[i] = lines[i];
            _starts.Add(start);
            start += lines[i].Length + 1;
        }
        Length = text.Length;
        Utf8Bytes = Encoding.UTF8.GetByteCount(text);
    }

    public override string ToString()
    {
        StringBuilder text = new(Length);
        for (int i = 0; i < _lines.Count; i++)
        {
            if (i > 0)
                _ = text.Append('\n');
            _ = text.Append(_lines[i]);
        }
        return text.ToString();
    }

    /// <summary>The character at the place (less than <see cref="Length"/>): a line break at the end of a line.</summary>
    public char CharAt(int offset)
    {
        int line = LineOf(offset);
        string text = _lines[line];
        int column = offset - _starts[line];
        return column < text.Length ? text[column] : '\n';
    }

    /// <summary>
    /// Applies the change to the lines it touches, if it keeps their number. False if it adds or removes lines: then nothing was changed,
    /// and the caller makes the text anew (<see cref="Reset"/>). The change must be of <see cref="Length"/>.
    /// </summary>
    public bool TryApplyWithinLines(TextOperation operation)
    {
        if (operation.ChangedRange() is not { } range)
            return true;

        // The whole lines it touches, as one piece of text
        int first = LineOf(range.Start);
        int last = LineOf(range.End);
        int pieceStart = _starts[first];
        string piece = string.Join('\n', Enumerable.Range(first, last - first + 1).Select(line => _lines[line]));

        string changed = operation.ApplyToPart(piece, pieceStart);
        string[] lines = changed.Split('\n');
        if (lines.Length != last - first + 1)
            return false;

        for (int i = 0; i < lines.Length; i++)
            _lines[first + i] = lines[i];
        // The lines after them move by what the change added or took
        int grownBy = changed.Length - piece.Length;
        for (int line = first + 1; line < _starts.Count; line++)
        {
            if (line <= last)
                _starts[line] = _starts[line - 1] + lines[line - first - 1].Length + 1;
            else if (grownBy != 0)
                _starts[line] += grownBy;
        }
        Length += grownBy;
        Utf8Bytes += Encoding.UTF8.GetByteCount(changed) - Encoding.UTF8.GetByteCount(piece);
        return true;
    }

    /// <summary>The line the place is on (a line break belongs to the line it ends; the end of the text to the last line).</summary>
    private int LineOf(int offset)
    {
        int index = _starts.BinarySearch(offset);
        return index >= 0 ? index : ~index - 1;
    }
}
