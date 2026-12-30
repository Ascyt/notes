using Notes.Features.Preferences.Options;

namespace Notes.Features.Keywords;

/// <summary>What a keyword may be called (docs/administration/keywords.md, Names).</summary>
public static class KeywordNames
{
    public const int MaxLength = 255;

    /// <summary>
    /// What a type, a path, a table, a link, code or brackets around a keyword are written with, or what is meant of its entry (<c>#phone</c>,
    /// <c>$title</c>), so that none of it is ever a part of one.
    /// </summary>
    public const string NeverInName = "/\\*:|[]()<>`#$";

    /// <summary>Whether the text can be a keyword, or a part of one (its prefix, or what comes after it).</summary>
    public static bool IsValid(string name)
        => OptionsParser.IsTitle(name, MaxLength) && !name.Any(c => char.IsWhiteSpace(c) || NeverInName.Contains(c));
}
