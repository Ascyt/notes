using System.Text.RegularExpressions;
using Notes.Features.Keywords;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.References;

/// <summary>What a reference shows (docs/usage/references.md, The three types).</summary>
public enum ReferenceType { Default, Link, Inplace }

/// <summary>
/// A reference to an entry, by its path or by a keyword it has, as it is written in a markdown file; or to a part of that file itself.
/// </summary>
/// <param name="Text">The path or the keyword, with its <c>#section</c> if it has one, without the type. Without either, only that.</param>
/// <param name="Type">The type that is written after it, or null.</param>
/// <param name="IsKeyword">
/// Whether it is a keyword rather than a path, or a part of the file itself (<see cref="IsOwnPart(string)"/>): what doesn't lead anywhere for the
/// reader is ordinary text then.
/// </param>
/// <param name="IsInBrackets">Whether a keyword is written in angle brackets, which some need. (For a path it makes no difference, and isn't said.)</param>
public sealed partial record EntryReference(string Text, ReferenceType? Type, bool IsKeyword = false, bool IsInBrackets = false)
{
    /// <summary>The types as they are written: after a reference (with a <c>:</c> before it), and in a configuration.</summary>
    public static IReadOnlyDictionary<string, ReferenceType> Types { get; } = new Dictionary<string, ReferenceType>(StringComparer.Ordinal)
    {
        ["default"] = ReferenceType.Default, ["link"] = ReferenceType.Link, ["inplace"] = ReferenceType.Inplace
    };

    /// <summary>
    /// Characters that an address can't have as they are, and that mean something in markdown: what has one is no reference, so that
    /// "**see ./a.md**" stays bold, and a row of a table a row.
    /// </summary>
    private const string NeverInPath = "<>\"`\\|*[]{}^";

    public static bool MayContain(char c) => !char.IsWhiteSpace(c) && c != '\0' && !NeverInPath.Contains(c);

    /// <summary>What the reference is written as in the file.</summary>
    public WrittenReference In(SourceFile file) => new(file.Directory, Text, IsKeyword, IsInBrackets) { File = IsKeyword ? file.Path : null };

    /// <summary>What a part of the file itself starts with.</summary>
    public static IReadOnlyList<char> OwnPartStarts { get; } = ['#', ReferenceVariables.Start];

    /// <summary>
    /// Whether the text names a part of the file it is in: a section or a field (<c>#phone</c>), or something about it (<c>$title</c>). Whether
    /// the file has it is another question. No keyword has one of these characters.
    /// </summary>
    public static bool IsOwnPart(string text)
        => text is ['#', not '#', ..] ? text.All(MayContain) : text is [ReferenceVariables.Start, ..] && ReferenceVariables.All.Contains(text[1..]);

    /// <summary>Whether the text may name parts of itself: false only if it doesn't. As <see cref="MayPathsBeIn"/> for paths.</summary>
    public static bool MayOwnPartsBeIn(string markdown) => OwnPartCandidate().IsMatch(markdown);

    [GeneratedRegex(@"(?<![\w/.#$])(?:#[^\s#]|\$[a-zA-Z])")]
    private static partial Regex OwnPartCandidate();

    /// <summary>The type written after a path or a keyword (null for none), and what is before it.</summary>
    public static (string Text, ReferenceType? Type) SplitType(string text)
    {
        int colon = text.LastIndexOf(':');
        return colon >= 0 && Types.TryGetValue(text[(colon + 1)..], out ReferenceType named) ? (text[..colon], named) : (text, null);
    }

    /// <summary>The reference to a path that the text is (all of it), or null if it is none.</summary>
    public static EntryReference? ParsePath(string written)
    {
        (string text, ReferenceType? type) = SplitType(written);
        bool isPath = text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)
            || (text.Length > 1 && text[0] == '/' && text[1] != '/');
        return isPath ? new EntryReference(text, type) : null;
    }

    /// <summary>
    /// The reference that the text is as a whole, by a path or by what can be a keyword, or null. Whether there is such a keyword is another
    /// question, which depends on who asks.
    /// </summary>
    public static EntryReference? ParseWhole(string written)
    {
        bool isInBrackets = written is ['<', .., '>'];
        string text = isInBrackets ? written[1..^1].Trim() : written;
        if (text == "" || text.Any(char.IsWhiteSpace) || (!isInBrackets && LengthWithoutPunctuation(text) != text.Length))
            return null;
        if (ParsePath(text) is { } path)
            return text.All(MayContain) ? path : null;
        (string keyword, ReferenceType? type) = SplitType(text);
        return KeywordNames.IsValid(ReferencedPart.Split(keyword).Name) ? new EntryReference(keyword, type, IsKeyword: true, isInBrackets) : null;
    }

    /// <summary>
    /// How much of what is written up to the next whitespace is the reference: the punctuation at its end belongs to the sentence ("see ./a.md,"),
    /// and so does a closing parenthesis that isn't opened in it ("(see ./a.md)"). A <c>?</c> stays, as a query may follow a path one day.
    /// </summary>
    public static int LengthWithoutPunctuation(ReadOnlySpan<char> written)
    {
        int unopened = written.Count(')') - written.Count('(');
        for (;;)
        {
            written = written.TrimEnd(",;:!");
            if (written.EndsWith("/..") || written.SequenceEqual(".."))
                return written.Length; // (the directory above)
            written = written.TrimEnd(".,;:!");
            if (unopened <= 0 || !written.EndsWith(")"))
                return written.Length;
            written = written[..^1];
            unopened--;
        }
    }

    /// <summary>
    /// Whether the text may have references to paths: false only if it has none. Quick, so that most texts needn't be parsed to find out.
    /// </summary>
    public static bool MayPathsBeIn(string markdown) => Candidate().IsMatch(markdown);

    /// <summary>
    /// Where a path starts that isn't in the middle of a word, an address, or the parentheses of a link; and the types, which make a link to a
    /// path a reference.
    /// </summary>
    [GeneratedRegex(@"(?<![\w./(])\.{0,2}/(?!/)|:default\b|:link\b|:inplace\b")]
    private static partial Regex Candidate();

    /// <summary>The path without its heading, and the heading with its <c>#</c> ("" without one).</summary>
    public static (string Path, string Fragment) SplitFragment(string path)
        => path.IndexOf('#') is >= 0 and int at ? (path[..at], path[at..]) : (path, "");

    /// <summary>The section that a path (or what is after its <c>#</c>) names, or null for none.</summary>
    public static string? SectionOf(string path)
    {
        string name = Uri.UnescapeDataString(SplitFragment(path).Fragment.TrimStart('#'));
        // (Also as the id is in the page, which an address may have)
        if (name.StartsWith(MarkdownAttributes.IdPrefix, StringComparison.Ordinal))
            name = name[MarkdownAttributes.IdPrefix.Length..];
        return name == "" ? null : name;
    }

    /// <summary>The name of an entry as a part of a path: as it is, but for what would end the path, or mean something else in it.</summary>
    public static string WrittenNameOf(string name)
    {
        string written = string.Concat(name.EnumerateRunes().Select(rune => rune.IsBmp && (!MayContain((char)rune.Value) || "#%:?".Contains((char)rune.Value))
            ? Uri.EscapeDataString(rune.ToString()) : rune.ToString()));
        (string withoutVariable, string? variable) = ReferenceVariables.Split(written);
        if (variable is not null)
            return withoutVariable + Uri.EscapeDataString(ReferenceVariables.Start.ToString()) + variable;
        // (What is at its end would be the punctuation of the sentence. EscapeDataString leaves some of it as it is.)
        int length = LengthWithoutPunctuation(written);
        return written[..length] + string.Concat(written[length..].Select(character => $"%{(int)character:X2}"));
    }

    /// <summary>
    /// The names from the root to what the path leads to from a directory, or null if it leads above the root or has a name that can't be one.
    /// </summary>
    /// <param name="path">The path, without a heading.</param>
    /// <param name="directory">The virtual path of the directory ("" for the root).</param>
    public static List<string>? NamesOf(string path, string directory)
    {
        List<string> names = path.StartsWith('/') ? [] : [.. directory.Split('/', StringSplitOptions.RemoveEmptyEntries)];
        foreach (string written in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (written == ".")
                continue;
            if (written == "..")
            {
                if (names.Count == 0)
                    return null;
                names.RemoveAt(names.Count - 1);
                continue;
            }
            // (Only names are decoded: an encoded slash or ".." is a part of a name, which no entry has)
            string name = Uri.UnescapeDataString(written);
            if (name is "." or ".." || name.Contains('/') || name.Contains('\\'))
                return null;
            names.Add(name);
        }
        return names;
    }
}
