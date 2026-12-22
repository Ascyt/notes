namespace Notes.Features.Markdown.References;

/// <summary>A path as it is written in a file, and the directory of that file, which it leads from.</summary>
public sealed record WrittenPath(string Directory, string Path);

/// <summary>A reference that was found in a text.</summary>
/// <param name="PathPosition">Where its path is written in the text (elsewhere than the reference, for a link with a definition).</param>
/// <param name="Start">Where all of it starts in the text.</param>
/// <param name="End">The first character after it.</param>
/// <param name="CanBeReplaced">Whether a file can be put in its place: not in the text of a link or the description of an image.</param>
public sealed record FoundReference(PathReference Reference, int PathPosition, int Start, int End, bool CanBeReplaced);

/// <summary>The references of a text, in order.</summary>
/// <param name="Took">How long looking for them took.</param>
/// <param name="TookTooLong">Whether it was given up.</param>
public sealed record ReferencesFound(IReadOnlyList<FoundReference> References, TimeSpan Took, bool TookTooLong = false);
