namespace Notes.Features.Components.DocumentedProperties;

/// <summary>A property of a JSON that is written in the app, as it is documented next to its editor (<see cref="_DocumentedProperties"/>).</summary>
/// <param name="Description">What it does, the values it takes, and what counts without it.</param>
/// <param name="IsRequired">Whether it can't be left out.</param>
public sealed record DocumentedProperty(string Name, string Description, bool IsRequired)
{
    /// <summary>
    /// The properties that a JSON Schema has of an object, or of each object in an array, in their order. Made from what the editor has, so
    /// that a new property is documented by itself.
    /// </summary>
    public static IReadOnlyList<DocumentedProperty> Of(Dictionary<string, object> schema)
    {
        Dictionary<string, object> written = schema.TryGetValue("items", out object? items) ? (Dictionary<string, object>)items : schema;
        string[] required = written.TryGetValue("required", out object? names) ? (string[])names : [];
        return [.. ((Dictionary<string, object>)written["properties"]).Select(property => new DocumentedProperty(property.Key,
            (string)((Dictionary<string, object>)property.Value)["description"], required.Contains(property.Key)))];
    }
}
