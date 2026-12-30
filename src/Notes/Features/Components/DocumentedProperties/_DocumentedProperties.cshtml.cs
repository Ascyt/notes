namespace Notes.Features.Components.DocumentedProperties;

/// <summary>What can be written in an editor for JSON, to be opened below it.</summary>
public sealed record _DocumentedProperties
{
    public const string Styles = "Features/Components/DocumentedProperties/_DocumentedProperties.css";

    /// <summary>The JSON Schema that the editor has, as JSON.</summary>
    public required string Schema { get; init; }

    /// <summary>The shortcut that opens and closes it.</summary>
    public string? Key { get; init; }

    /// <summary>Which of several on a page it is, for the page's script, or null.</summary>
    public string? Of { get; init; }

    /// <summary>Whether the page's script shows it later.</summary>
    public bool IsHidden { get; init; }
}
