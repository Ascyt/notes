using System.Text;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>Adds the text of one file piece by piece, and keeps where in the file it is.</summary>
internal sealed class PartAdder(StringBuilder whole, List<SourcePart> parts, string text, SourceFile file)
{
    private int _line = 1, _lineStart;

    /// <summary>How far the text of the file was added or skipped.</summary>
    public int Position { get; private set; }

    public void AddUpTo(int end)
    {
        if (end <= Position)
            return;
        StartPart();
        _ = whole.Append(text, Position, end - Position);
        Skip(end);
    }

    /// <summary>Adds something that isn't in the file itself.</summary>
    public void AddInstead(string content)
    {
        StartPart();
        _ = whole.Append(content);
    }

    public void Skip(int end)
    {
        for (; Position < end; Position++)
        {
            bool isInsideBreak = text[Position] == '\r' && Position + 1 < text.Length && text[Position + 1] == '\n';
            if (text[Position] is not ('\r' or '\n') || isInsideBreak)
                continue;
            _line++;
            _lineStart = Position + 1;
        }
    }

    private void StartPart() => parts.Add(new SourcePart(whole.Length, file, _line, Position - _lineStart + 1));
}
