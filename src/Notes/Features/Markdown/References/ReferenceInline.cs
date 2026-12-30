using System.Text.RegularExpressions;
using Markdig.Syntax.Inlines;
using Notes.Features.Keywords;
using Notes.Features.Lists.Fields;

namespace Notes.Features.Markdown.References;

/// <summary>The start of a keyword that a backslash makes ordinary text: the backslash, which isn't shown, and the character after it.</summary>
internal sealed class EscapedKeywordInline : LiteralInline
{
    /// <summary>The reference it would be without the backslash.</summary>
    public required EntryReference Reference { get; init; }
}

/// <summary>
/// A reference in the text of a markdown file. What it shows is inside it, so that whatever only looks for the text (the id of a heading, the
/// description of an image) finds it.
/// </summary>
public sealed partial class ReferenceInline : ContainerInline
{
    public required EntryReference Reference { get; init; }

    /// <summary>All of it as it is written, or null for one that was written as a link (<c>[text](./a.md:default)</c>).</summary>
    public string? Written { get; init; }

    public string? Title { get; init; }

    /// <summary>Where its path or keyword is written in the text, if that is elsewhere (the definition of a link).</summary>
    public int? DefinedAt { get; init; }

    public int TextPosition => DefinedAt ?? Span.Start;

    /// <summary>Whether it is in the text of a link or the description of an image, where it is only text.</summary>
    public bool IsInLink
    {
        get
        {
            for (ContainerInline? around = Parent; around is not null; around = around.Parent)
                if (around is LinkInline or ReferenceInline)
                    return true;
            return false;
        }
    }

    /// <summary>Whether it was looked up. One that wasn't (a text with too many) is ordinary text.</summary>
    public bool IsLookedUp { get; set; }

    /// <summary>The field of a list that it is the value of (one of the type <c>reference</c>), or null.</summary>
    public ListField? InField { get; set; }

    /// <summary>Whether it is the end of an HTML element, which is written as a path in angle brackets is: ordinary text, if nothing is there.</summary>
    public static bool IsClosingTag(string written) => ClosingTag().IsMatch(written);

    [GeneratedRegex("^</[A-Za-z][A-Za-z0-9-]*>$")]
    private static partial Regex ClosingTag();

    /// <summary>What it shows.</summary>
    public ReferenceType Type => ItemReferences.TypeOf(Reference, Target, InField);

    /// <summary>The color of its link or card, or null for the usual one.</summary>
    public KeywordColor? PreviewColor => Target is null ? null : ItemReferences.PreviewColorOf(Target, InField);

    /// <summary>The color of what is put in its place, or null for that of the text around it.</summary>
    public KeywordColor? InplaceColor => Target is null ? null : ItemReferences.InplaceColorOf(Target, InField);

    /// <summary>
    /// What it shows in place of what is written, or null for that: something about the entry, or the value of a field, and otherwise the title.
    /// (A value that is to be put in place has been, unless that would be too much: then it is a link.)
    /// </summary>
    public string? TextOr(string? title) => Target switch
    {
        { Variable: not null } => Target.Value,
        { Value: { } value } when Type != ReferenceType.Inplace => value,
        _ => title
    };

    /// <summary>Whether it is only text: something about the entry that is put in place.</summary>
    public bool IsOnlyValue => Target is { Variable: not null, Value: not null } && Type == ReferenceType.Inplace;

    /// <summary>Where it leads for who reads it, or null if nowhere.</summary>
    public ReferenceTarget? Target { get; set; }
}
