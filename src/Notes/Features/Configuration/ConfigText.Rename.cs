using System.Text;
using System.Text.Json;

namespace Notes.Features.Configuration;

// Renaming properties, for the migrations
public static partial class ConfigText
{
    /// <summary>What stands for an item of an array in the path of a property (<see cref="RenameProperties"/>).</summary>
    public const string ArrayItem = "[]";

    /// <summary>
    /// The text with the properties chosen renamed, wherever in it they are. Nothing else changes, comments included. Null if the text isn't valid
    /// JSON.
    /// </summary>
    /// <param name="isRenamed">
    /// Whether the property is renamed, by its path from the root: the names of the properties it is in and its own, with <see cref="ArrayItem"/>
    /// for an item of an array (<c>files</c>, <c>[]</c>, <c>options</c>, <c>pinned</c>).
    /// </param>
    public static string? RenameProperties(string text, string newName, Func<IReadOnlyList<string>, bool> isRenamed)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        List<(int Start, int End)> found = [];
        List<string> path = [];
        try
        {
            Utf8JsonReader reader = new(bytes, ReaderOptions);
            while (reader.Read())
            {
                string name;
                if (reader.TokenType == JsonTokenType.PropertyName)
                    name = reader.GetString()!;
                else if (reader.TokenType == JsonTokenType.StartArray)
                    name = ArrayItem;
                else
                    continue;

                // A property of the root is at depth 1. What is in an array is one deeper than the array, whose own depth is that of its property.
                int parents = reader.TokenType == JsonTokenType.StartArray ? reader.CurrentDepth : reader.CurrentDepth - 1;
                path.RemoveRange(parents, path.Count - parents);
                path.Add(name);
                if (reader.TokenType == JsonTokenType.PropertyName && isRenamed(path))
                    found.Add(((int)reader.TokenStartIndex, (int)reader.TokenStartIndex + reader.ValueSpan.Length + 2)); // (with its quotes)
            }
        }
        catch (JsonException)
        {
            return null;
        }

        // From the last one, so that the others stay where they are
        foreach ((int start, int end) in Enumerable.Reverse(found))
            bytes = Replace(bytes, start, end, Quote(newName));
        return Encoding.UTF8.GetString(bytes);
    }
}
