namespace Notes.Features.Markdown.Fields;

/// <summary>A field of a file as it is kept in memory for the table of its list: one line of the file, or a longer value.</summary>
/// <param name="Name">As it is written in the file.</param>
/// <param name="Text">Its value without the space around it, or only its start (<see cref="IsCut"/>); empty for an empty field.</param>
/// <param name="IsLonger">Whether it is written between the line of the name and one with only "::".</param>
/// <param name="Line">The line of the name, counted from 1.</param>
/// <param name="IsCut">Whether the value goes on after <paramref name="Text"/>.</param>
public sealed record FieldValue(string Name, string Text, bool IsLonger, int Line, bool IsCut)
{
    /// <summary>The most characters that are kept of a value: more than a cell of a table has room for.</summary>
    public const int MostKept = 1000;

    public bool IsEmpty => Text == "";

    /// <summary>All fields of a file, in order, also the empty ones.</summary>
    public static IReadOnlyList<FieldValue> AllIn(string text)
        => text.Contains("::") ? [.. new WrittenFields(text).InOrder.Select(written => Of(written, text))] : [];

    internal static FieldValue Of(WrittenField written, string text)
    {
        ReadOnlySpan<char> value = text.AsSpan(written.Value.Start, written.Value.End - written.Value.Start).Trim();
        bool isCut = value.Length > MostKept;
        if (isCut)
        {
            // (Between two words, unless there is no space anywhere near)
            ReadOnlySpan<char> kept = value[..MostKept];
            int space = kept.LastIndexOfAny(" \t\r\n");
            value = space > MostKept / 2 ? kept[..space].TrimEnd() : char.IsHighSurrogate(kept[^1]) ? kept[..^1] : kept;
        }
        return new FieldValue(written.Name, value.ToString(), written.IsLonger, written.FirstLine + 1, isCut);
    }

    /// <summary>The field as it is written in a file, with the line break after it.</summary>
    internal static string Written(string name, string value, bool isLonger) => isLonger ? $"{name}::\n{value}\n::\n" : $"{name}:: {value}\n";

    /// <summary>
    /// Whether the value is still the whole value of the field once it is <see cref="Written"/>. A longer one isn't if a line of it ends the
    /// field (another field, code that isn't closed).
    /// </summary>
    internal static bool IsReadBack(string name, string value, bool isLonger)
    {
        string written = Written(name, value, isLonger);
        return new WrittenFields(written).InOrder is [{ } only] && only.Name == name && written[only.Value.Start..only.Value.End].Trim() == value;
    }
}
