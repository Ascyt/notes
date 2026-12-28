namespace Notes.Features.Components.DocumentedProperties;

/// <summary>What an editor for JSON starts with where nothing is set, so that nobody has to write the brackets and quotes by hand.</summary>
public static class JsonSkeleton
{
    /// <summary>
    /// For an array of objects, one with every property that is required, each an empty text; for an object the same, or a line to write in if
    /// nothing is required.
    /// </summary>
    public static string Of(DocumentedProperty whole)
    {
        string[] required = [.. whole.Properties.Where(property => property.IsRequired).Select(property => $"\"{property.Name}\": \"\"")];
        return whole.Type.StartsWith("array", StringComparison.Ordinal) ? $"[\n    {{ {string.Join(", ", required)} }}\n]"
            : $"{{\n    {string.Join(",\n    ", required)}\n}}";
    }
}
