using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists.Changes;

/// <summary>
/// What the text of an item becomes when it follows a change of the definition of its list (docs/usage/lists.md, When the definition changes).
/// Everything but the fields in question stays as it is, character by character.
/// </summary>
/// <param name="after">The new definition, whose order says where a new field goes.</param>
/// <param name="deletedValues">The removed fields whose values are deleted too, not only the empty ones.</param>
public sealed class ItemMigration(ListDefinition after, ListDefinitionChange change, IReadOnlySet<string> deletedValues)
{
    /// <summary>A field as it should be read back from the new text.</summary>
    private readonly record struct Meant(string Name, string Value, bool IsLonger);

    private readonly Dictionary<string, string> _newNames = change.Renamed.ToDictionary(field => field.From, field => field.To.Name,
        StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _removed = new(change.Removed.Select(field => field.Name), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The new text of an item that followed the definition before, which is the same if nothing in it changes. Null if it can't be changed
    /// without another field being read differently (a lone "::" further down would end a field that is new): it is left alone then.
    /// </summary>
    public string? TextFor(string text)
    {
        string lineBreak = text.Contains("\r\n") ? "\r\n" : "\n";
        List<Meant> meant = [];
        IReadOnlyList<WrittenField> written = new WrittenFields(text).InOrder;

        // From the last one to the first, so that the places of those before stay right
        string changed = text;
        foreach (WrittenField field in written.Reverse())
        {
            string value = ValueOf(field, text);
            if (_removed.Contains(field.Name) && (value.Length == 0 || deletedValues.Contains(field.Name)))
            {
                changed = Without(changed, field);
                continue;
            }
            string name = _newNames.GetValueOrDefault(field.Name, field.Name);
            changed = changed[..field.Start] + name + changed[(field.Start + field.Name.Length)..];
            meant.Insert(0, new Meant(name, value, field.IsLonger));
        }
        if (!IsReadAs(changed, meant))
            return null;

        foreach (ListField field in change.Added)
        {
            changed = With(changed, field, meant, lineBreak);
            if (!IsReadAs(changed, meant))
                return null;
        }
        return changed;
    }

    private static string ValueOf(WrittenField field, string text) => text[field.Value.Start..field.Value.End].Trim();

    private static bool IsReadAs(string text, List<Meant> meant)
        => new WrittenFields(text).InOrder.Select(field => new Meant(field.Name, ValueOf(field, text), field.IsLonger)).SequenceEqual(meant);

    // ---- Removing a field

    private static string Without(string text, WrittenField field)
    {
        string before = text[..field.Start];
        string rest = text[AfterLineBreak(text, field.End)..];
        // What was set apart by blank lines on both sides leaves one of them, and none at the end of the file
        if (EndsWithBlankLine(before) || before == "")
            rest = StartsWithBlankLine(rest) ? rest[AfterLineBreak(rest, rest.AsSpan().IndexOfAny('\r', '\n'))..] : rest;
        if (rest == "" && EndsWithBlankLine(before))
            before = before[..^(before.EndsWith("\r\n") ? 2 : 1)];
        return before + rest;
    }

    // ---- Adding a field

    /// <summary>The text with the field after the one before it in the definition, wherever that is in the item.</summary>
    /// <param name="meant">The fields of the text, which gets the new one too.</param>
    private string With(string text, ListField field, List<Meant> meant, string lineBreak)
    {
        bool isLonger = field.Type.TakesLongerValues;
        string block = NewItem.Written(field).ReplaceLineEndings(lineBreak);
        IEnumerable<Meant> added = (field.Defaults.Count > 0 ? field.Defaults : [""])
            .Select(value => new Meant(field.Name, value.ReplaceLineEndings(lineBreak), isLonger));

        IReadOnlyList<WrittenField> written = new WrittenFields(text).InOrder;
        int inDefinition = after.Fields.Index().First(other => other.Item == field).Index;

        // The nearest field before it that the item has, otherwise the nearest one after it
        foreach (ListField previous in after.Fields.Take(inDefinition).Reverse())
            if (written.Index().LastOrDefault(other => IsNamed(other.Item, previous)) is { Item: { } neighbor } found)
            {
                meant.InsertRange(found.Index + 1, added);
                // (As in a new item: what has several lines is set apart by blank ones)
                return Inserted(text, AfterLineBreak(text, neighbor.End), block, isLonger || neighbor.IsLonger, isLonger, lineBreak);
            }
        foreach (ListField next in after.Fields.Skip(inDefinition + 1))
            if (written.Index().FirstOrDefault(other => IsNamed(other.Item, next)) is { Item: { } neighbor } found)
            {
                meant.InsertRange(found.Index, added);
                return Inserted(text, neighbor.Start, block, isLonger, isLonger || neighbor.IsLonger, lineBreak);
            }

        // An item without any: below its heading, if it begins with one, before everything else
        int lineEnd = text.AsSpan().IndexOfAny('\r', '\n');
        int start = text.StartsWith("# ") ? AfterLineBreak(text, lineEnd < 0 ? text.Length : lineEnd) : 0;
        meant.InsertRange(0, added);
        return Inserted(text, start, block, true, true, lineBreak);
    }

    private static bool IsNamed(WrittenField written, ListField field) => written.Name.Equals(field.Name, StringComparison.OrdinalIgnoreCase);

    /// <param name="at">The start of a line, or the end of the text.</param>
    private static string Inserted(string text, int at, string block, bool isApartBefore, bool isApartAfter, string lineBreak)
    {
        (string before, string rest) = (text[..at], text[at..]);
        // (The last line of a file may have no line break)
        if (before != "" && before[^1] is not ('\n' or '\r'))
            before += lineBreak;
        if (isApartBefore && before != "" && !EndsWithBlankLine(before))
            before += lineBreak;
        if (isApartAfter && rest != "" && !StartsWithBlankLine(rest))
            block += lineBreak;
        return before + block + rest;
    }

    // ---- Lines

    private static bool EndsWithBlankLine(string text)
    {
        if (text == "" || text[^1] is not ('\n' or '\r'))
            return false;
        int end = text.Length - (text.EndsWith("\r\n") ? 2 : 1);
        int start = text.AsSpan(0, end).LastIndexOfAny('\r', '\n') + 1;
        return text.AsSpan(start, end - start).IsWhiteSpace();
    }

    private static bool StartsWithBlankLine(string text)
    {
        int lineEnd = text.AsSpan().IndexOfAny('\r', '\n');
        return lineEnd >= 0 && text.AsSpan(0, lineEnd).IsWhiteSpace();
    }

    private static int AfterLineBreak(string text, int lineEnd)
        => lineEnd >= text.Length ? text.Length : text.AsSpan(lineEnd).StartsWith("\r\n") ? lineEnd + 2 : lineEnd + 1;
}
