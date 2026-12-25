using System.Text.RegularExpressions;

namespace Notes.Features.Markdown.Fields;

/// <summary>
/// Tells line by line what is in code, math or a box (<c>:::</c>), where nothing is a field. Only of what starts at the outermost level: a line
/// without an indent, as a field is one, ends what is in a list anyway.
/// </summary>
internal sealed partial class FencedLines
{
    /// <summary>More of them in each other can't be rendered, and would take long to look through.</summary>
    private const int MostBoxes = 1000;

    private (char Character, int Length)? _code;
    private readonly List<int> _boxes = []; // by how many colons each was opened with, from the outside in
    private bool _isInItem;

    [GeneratedRegex(@"^(?:[-*+.]|[0-9A-Za-z]{1,9}[.)])(?:[ \t]|$)")]
    private static partial Regex ItemMarker();

    /// <summary>Whether the line is in one of them, or is one of its fences. Asked for each line, in order.</summary>
    public bool Takes(ReadOnlySpan<char> line)
    {
        int indent = line.IndexOfAnyExcept(' ');
        ReadOnlySpan<char> written = line.Trim(" \t");
        if (written.IsEmpty)
            return _code is not null || _boxes.Count > 0;
        char character = written[0];
        int length = written.IndexOfAnyExcept(character);
        bool isAlone = length < 0;
        if (isAlone)
            length = written.Length;
        bool mayBeFence = indent <= 3 && line[indent] != '\t';

        // Closed by at least as many colons as it was opened with, from the outside in: also from within code, which ends with it
        if (mayBeFence && isAlone && character == ':' && length >= 3 && _boxes.FindIndex(opened => opened <= length) is >= 0 and int closed)
        {
            _boxes.RemoveRange(closed, _boxes.Count - closed);
            _code = null;
            return true;
        }
        if (_code is { } code)
        {
            if (mayBeFence && isAlone && character == code.Character && length >= code.Length)
                _code = null;
            return true;
        }
        if (mayBeFence && (indent == 0 || !_isInItem))
        {
            if (character switch
                {
                    '`' => length >= 3 && !written[length..].Contains('`'),
                    '~' => length >= 3,
                    '$' => length == 2 && isAlone,
                    _ => false
                })
            {
                _code = (character, length);
                return true;
            }
            if (character == ':' && length >= 3)
            {
                if (_boxes.Count < MostBoxes)
                    _boxes.Add(length);
                return true;
            }
        }

        bool isItem = ItemMarker().IsMatch(written);
        _isInItem = isItem || (_isInItem && indent > 0);
        return _boxes.Count > 0;
    }
}
