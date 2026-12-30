using System.Text;
using System.Text.Json;

namespace Notes.Features.Configuration;

// Taking properties out, wherever in the objects of a text they are
public static partial class ConfigText
{
    /// <param name="Start">Where its name starts.</param>
    /// <param name="PreviousEnd">Where the value of the property before it in its object ends, or -1 if it is the first one.</param>
    private sealed record PropertySpan(int Start, int End, int PreviousEnd);

    /// <summary>
    /// The object (its text) without the properties chosen, with the commas that belong to them. Nothing else changes, comments included. Null if
    /// it isn't an object.
    /// </summary>
    /// <param name="isRemoved">
    /// Whether the property goes, by its path: the names of the properties it is in and its own. What is in an array isn't looked at.
    /// </param>
    public static string? RemoveProperties(string objectText, Func<IReadOnlyList<string>, bool> isRemoved)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(objectText);
        try
        {
            // One at a time: the positions of the others change
            for (;;)
            {
                Utf8JsonReader reader = new(bytes, ReaderOptions);
                if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                    return null;
                if (FindProperty(ref reader, [], isRemoved) is not { } found)
                    return Encoding.UTF8.GetString(bytes);
                bytes = Without(bytes, found);
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The first property chosen in the object that the reader is at the start of, or null; the reader is then at its end.</summary>
    private static PropertySpan? FindProperty(ref Utf8JsonReader reader, List<string> path, Func<IReadOnlyList<string>, bool> isChosen)
    {
        int previousEnd = -1;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            int start = (int)reader.TokenStartIndex;
            path.Add(reader.GetString()!);
            bool isThis = isChosen(path);
            _ = reader.Read();
            if (!isThis && reader.TokenType == JsonTokenType.StartObject)
            {
                if (FindProperty(ref reader, path, isChosen) is { } inside)
                    return inside;
            }
            else
            {
                reader.Skip();
            }
            int end = (int)reader.BytesConsumed;
            if (isThis)
                return new PropertySpan(start, end, previousEnd);
            previousEnd = end;
            path.RemoveAt(path.Count - 1);
        }
        return null;
    }

    /// <summary>The comma after the property goes with it; the last one takes the comma before it along instead.</summary>
    private static byte[] Without(byte[] bytes, PropertySpan property)
    {
        (int start, int end, int previousEnd) = property;
        int afterComma = AfterSeparator(bytes, end);
        if (afterComma >= 0)
            return Replace(bytes, start, afterComma, "");
        if (previousEnd < 0)
            return Replace(bytes, start, end, "");
        int afterCommaBefore = AfterSeparator(bytes, previousEnd);
        if (afterCommaBefore < 0 || afterCommaBefore >= start)
            return Replace(bytes, previousEnd, end, "");
        // (A comment is between the two, which stays)
        int comma = Array.IndexOf(bytes, (byte)',', previousEnd);
        return Replace(Replace(bytes, start, end, ""), comma, comma + 1, "");
    }
}
