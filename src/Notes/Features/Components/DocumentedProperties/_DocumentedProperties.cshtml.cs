namespace Notes.Features.Components.DocumentedProperties;

/// <summary>What can be written in an editor for JSON, to be opened below it.</summary>
public sealed record _DocumentedProperties
{
    public required IReadOnlyList<DocumentedProperty> Properties { get; init; }

    /// <summary>The shortcut that opens and closes it.</summary>
    public string? Key { get; init; }
}
