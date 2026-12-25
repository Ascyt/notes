using Notes.Features.Markdown.CommonMark;

namespace Notes.Features.Markdown.Fields;

/// <summary>
/// Writes fields as Markdown that other apps show as they are here (docs/usage/commonmark.md): each name in bold, with its value next to it, or
/// below it for a longer one. What is in the values is left to <see cref="CommonMarkTranslator"/>.
/// </summary>
internal static class FieldsTranslation
{
    public static void Write(FieldsBlock fields, SourceEdits edits)
    {
        int start = fields.Span.Start, end = fields.Span.End + 1;
        List<FieldBlock> shown = [.. fields.OfType<FieldBlock>().Where(field => field.HasValue)];
        bool isApart = edits.IsLineBeforeBlank(start) || edits.IsLineAfterBlank(end);
        foreach (FieldBlock empty in fields.OfType<FieldBlock>().Where(field => !field.HasValue))
        {
            // (Where nothing else is between two paragraphs, a blank line stays)
            bool leavesBlank = shown.Count == 0 && !isApart && empty == fields.LastChild;
            edits.Delete(empty.Written.Start, leavesBlank ? empty.Written.End : edits.NextLineOf(empty.Written.End));
        }
        if (shown.Count == 0)
            return;

        // Here a field ends the paragraph before it, and is none itself
        if (!edits.IsLineBeforeBlank(start))
            edits.Insert(shown[0].Written.Start, edits.NewLineAt(start));
        foreach (FieldBlock field in shown)
            WriteField(field, isLast: field == shown[^1], edits);
        if (!shown[^1].Written.IsLonger && !edits.IsLineAfterBlank(end))
            edits.Insert(shown[^1].Written.End, edits.NewLineAt(start));
    }

    private static void WriteField(FieldBlock field, bool isLast, SourceEdits edits)
    {
        WrittenField written = field.Written;
        string name = $"**{written.Name}:**";
        if (!written.IsLonger)
        {
            edits.Replace(written.Start, written.Value.Start, name + " ");
            if (!isLast)
                edits.Insert(written.Value.End, "\\"); // (a line break would only be a space)
            return;
        }
        int nameEnd = edits.LineEndOf(written.Start);
        edits.Replace(written.Start, nameEnd, name + (edits.IsLineAfterBlank(nameEnd) ? "" : edits.NewLineAt(written.Start)));
        int closing = written.Value.End;
        if (edits.IsLineAfterBlank(closing))
            edits.DeleteLine(closing);
        else
            edits.Delete(closing, written.End);
    }
}
