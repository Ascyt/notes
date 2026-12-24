using System.Text;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.CommonMark;

/// <summary>
/// Changes to a text, by their places in it as it was. Everything that isn't changed stays exactly as it was written. Of changes that
/// overlap, the one that starts first counts, and with it everything in it.
/// </summary>
internal sealed class SourceEdits(string source)
{
    /// <summary>At the same place, what closes something comes first, and what starts the line comes before what is in it.</summary>
    private enum Kind { Closing, LineStart, Opening, Replacement }

    private sealed record Edit(int Start, int End, string Text, Kind Kind, int Order);

    private readonly List<Edit> _edits = [];

    /// <summary>What is put into the start of lines (by where the line starts), which more lines at that place need too.</summary>
    private readonly Dictionary<int, List<(int Position, string Text)>> _lineStarts = [];

    /// <summary>By how much a marker of a list gets wider, by where it is.</summary>
    private readonly Dictionary<int, int> _widened = [];

    private readonly HashSet<int> _deletedLines = [];

    private readonly string _newLine = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    /// <param name="end">The first character that stays.</param>
    public void Replace(int start, int end, string text) => Add(start, end, text, Kind.Replacement);

    public void Delete(int start, int end) => Replace(start, end, "");

    /// <summary>Takes away the whole line of the place, with what is put into its start.</summary>
    public void DeleteLine(int position)
    {
        int line = LineStartOf(position);
        Delete(line, NextLineOf(line));
        _ = _deletedLines.Add(line);
    }

    public void Insert(int position, string text) => Add(position, position, text, Kind.Opening);

    /// <summary>Puts text around a part, inside what was put around it before.</summary>
    public void Surround(int start, int end, string before, string after)
    {
        Insert(start, before);
        Add(end, end, after, Kind.Closing);
    }

    private void Add(int start, int end, string text, Kind kind)
        => _edits.Add(new Edit(start, end, text, kind, kind == Kind.Closing ? -_edits.Count : _edits.Count));

    /// <summary>Puts something into the start of a line, such as an indent. What is further out has to come first.</summary>
    public void InsertAtLineStart(int position, string text)
    {
        Add(position, position, text, Kind.LineStart);
        int line = LineStartOf(position);
        if (!_lineStarts.TryGetValue(line, out List<(int, string)>? inLine))
            _lineStarts[line] = inLine = [];
        inLine.Add((position, text));
    }

    /// <summary>Replaces the one character of a list's marker by a longer one.</summary>
    public void WidenMarker(int position, string marker)
    {
        Replace(position, position + 1, marker);
        _widened[position] = marker.Length - 1;
    }

    /// <summary>A line break, and what a line starts with that goes on with what is at the place: its indent, and the "> " of quotes.</summary>
    public string NewLineAt(int position) => _newLine + PrefixOf(position);

    /// <summary>The same with a blank line between.</summary>
    public string BlankLineAt(int position)
    {
        string prefix = PrefixOf(position);
        return _newLine + prefix.TrimEnd() + _newLine + prefix;
    }

    private string PrefixOf(int position)
    {
        int line = LineStartOf(position);
        List<(int Position, string Text)> inserted = _lineStarts.GetValueOrDefault(line) ?? [];
        StringBuilder prefix = new();
        for (int i = line; i <= position; i++)
        {
            foreach ((_, string text) in inserted.Where(part => part.Position == i))
                _ = prefix.Append(text);
            if (i == position)
                break;
            // (The marker of a list item is only on its first line)
            _ = prefix.Append(source[i] is '>' or '\t' ? source[i] : ' ').Append(' ', _widened.GetValueOrDefault(i));
        }
        return prefix.ToString();
    }

    /// <summary>Whether only spaces and the "> " of quotes are before the place on its line.</summary>
    public bool IsFirstInLine(int position) => source.AsSpan(LineStartOf(position)..position).IndexOfAnyExcept(" \t>") < 0;

    public bool IsLineBeforeBlank(int position)
    {
        int line = LineStartOf(position);
        return line == 0 || IsBlank(LineStartOf(line - 1));
    }

    public bool IsLineAfterBlank(int position)
    {
        int next = NextLineOf(position);
        return next >= source.Length || IsBlank(next);
    }

    /// <summary>Whether the line has nothing but the "> " of quotes.</summary>
    private bool IsBlank(int lineStart) => source.AsSpan(lineStart..LineEndOf(lineStart)).IndexOfAnyExcept(" \t>") < 0;

    public int LineStartOf(int position) => source.AsSpan(0, position).LastIndexOf('\n') + 1;

    /// <summary>Where the line break after the place is, or the end of the text.</summary>
    public int LineEndOf(int position)
    {
        int length = source.AsSpan(position).IndexOf('\n');
        if (length < 0)
            return source.Length;
        int end = position + length;
        return end > position && source[end - 1] == '\r' ? end - 1 : end;
    }

    /// <summary>Where the line after the one of the place starts, or the end of the text.</summary>
    public int NextLineOf(int position)
    {
        int length = source.AsSpan(position).IndexOf('\n');
        return length < 0 ? source.Length : position + length + 1;
    }

    /// <summary>The text with the changes, or null if it would get longer than <paramref name="mostCharacters"/>.</summary>
    public string? Apply(int mostCharacters, RenderingTime time)
    {
        StringBuilder result = new(source.Length);
        int position = 0;
        foreach (Edit edit in _edits.OrderBy(edit => edit.Start).ThenBy(edit => edit.Kind).ThenBy(edit => edit.Order))
        {
            time.ThrowIfOver();
            if (edit.Start < position || (edit.Kind == Kind.LineStart && _deletedLines.Contains(LineStartOf(edit.Start))))
                continue;
            if ((long)result.Length + edit.Start - position + edit.Text.Length > mostCharacters)
                return null;
            _ = result.Append(source, position, edit.Start - position).Append(edit.Text);
            position = edit.End;
        }
        return (long)result.Length + source.Length - position > mostCharacters ? null
            : result.Append(source, position, source.Length - position).ToString();
    }
}
