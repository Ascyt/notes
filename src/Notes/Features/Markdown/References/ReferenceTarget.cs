namespace Notes.Features.Markdown.References;

/// <summary>Where a reference leads, for who reads it.</summary>
/// <param name="Address">The address it is a link to.</param>
/// <param name="ShownFile">
/// The physical path of what can be shown in a card or in place (a markdown or media file the reader may open). Null for anything else, which
/// is only a link.
/// </param>
public sealed record ReferenceTarget(string Address, string? ShownFile = null);
