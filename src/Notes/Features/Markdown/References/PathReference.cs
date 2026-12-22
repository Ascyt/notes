using System.Text.RegularExpressions;

namespace Notes.Features.Markdown.References;

/// <summary>What a reference shows (docs/usage/references.md, The three types).</summary>
public enum ReferenceType { Default, Link, Inplace }

/// <summary>A reference to an entry by its path, as it is written in a markdown file.</summary>
/// <param name="Path">The path, with its <c>#heading</c> if it has one, without the type.</param>
/// <param name="Type">The type that is written after it, or null.</param>
public sealed partial record PathReference(string Path, ReferenceType? Type)
{
    private static readonly (string Suffix, ReferenceType Type)[] Types =
        [(":default", ReferenceType.Default), (":link", ReferenceType.Link), (":inplace", ReferenceType.Inplace)];

    /// <summary>
    /// Characters that an address can't have as they are, and that mean something in markdown: what has one is no reference, so that
    /// "**see ./a.md**" stays bold, and a row of a table a row.
    /// </summary>
    private const string NeverInPath = "<>\"`\\|*[]{}^";

    public static bool MayContain(char c) => !char.IsWhiteSpace(c) && c != '\0' && !NeverInPath.Contains(c);

    /// <summary>The reference that the text is (all of it), or null if it is none.</summary>
    public static PathReference? Parse(string text)
    {
        ReferenceType? type = null;
        foreach ((string suffix, ReferenceType named) in Types)
            if (text.EndsWith(suffix, StringComparison.Ordinal))
            {
                type = named;
                text = text[..^suffix.Length];
                break;
            }

        bool isPath = text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)
            || (text.Length > 1 && text[0] == '/' && text[1] != '/');
        return isPath ? new PathReference(text, type) : null;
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
    /// Whether the text may have references: false only if it has none. Quick, so that most texts needn't be parsed to find out.
    /// </summary>
    public static bool MayBeIn(string markdown) => Candidate().IsMatch(markdown);

    /// <summary>
    /// Where a path starts that isn't in the middle of a word, an address, or the parentheses of a link; and the types, which make a link to a
    /// path a reference.
    /// </summary>
    [GeneratedRegex(@"(?<![\w./(])\.{0,2}/(?!/)|:default\b|:link\b|:inplace\b")]
    private static partial Regex Candidate();

    /// <summary>The path without its heading, and the heading with its <c>#</c> ("" without one).</summary>
    public static (string Path, string Fragment) SplitFragment(string path)
        => path.IndexOf('#') is >= 0 and int at ? (path[..at], path[at..]) : (path, "");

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
