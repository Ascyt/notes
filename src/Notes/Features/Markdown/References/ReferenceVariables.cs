namespace Notes.Features.Markdown.References;

/// <summary>What a reference can show about its entry (docs/usage/references.md, Something about the entry): <c>@johndoe$title</c>.</summary>
public static class ReferenceVariables
{
    public const char Start = '$';

    public const string Title = "title", Name = "name", FileName = "fileName", Path = "path", Directory = "directory", Modified = "modified",
        Created = "created", Size = "size";

    /// <summary>All of them, in the order they are suggested in.</summary>
    public static IReadOnlyList<string> All { get; } = [Title, Name, FileName, Path, Directory, Modified, Created, Size];

    /// <summary>The path or keyword without the variable after it, and that; null for none. (Any other <c>$</c> is a character like any other.)</summary>
    public static (string Text, string? Variable) Split(string text)
        => text.LastIndexOf(Start) is > 0 and int start && text[(start + 1)..] is var name && All.Contains(name) ? (text[..start], name) : (text, null);
}

/// <summary>What of its entry a reference names: a section or a field, something about the entry, or neither.</summary>
/// <param name="Fragment">The section with its <c>#</c>, or "".</param>
/// <param name="Variable">One of <see cref="ReferenceVariables.All"/>, or null.</param>
public readonly record struct ReferencedPart(string Fragment, string? Variable = null)
{
    /// <summary>What a reference to the file it is in names (<see cref="EntryReference.IsOwnPart(string)"/>).</summary>
    public static ReferencedPart OfOwn(string written)
        => written[0] == ReferenceVariables.Start ? new ReferencedPart("", written[1..]) : new ReferencedPart(written);

    /// <summary>What a written path or keyword names, and that without it.</summary>
    public static (string Name, ReferencedPart Part) Split(string written)
    {
        (string path, string fragment) = EntryReference.SplitFragment(written);
        if (fragment != "")
            return (path, new ReferencedPart(fragment));
        (path, string? variable) = ReferenceVariables.Split(path);
        return (path, new ReferencedPart("", variable));
    }
}
