using System.Net;
using System.Text.RegularExpressions;

namespace Notes.Features.Markdown.Cards;

/// <summary>The part of a rendered file that a card shows: its start, a section, or the value of a field, and no more than could fit.</summary>
internal static partial class CardBlocks
{
    /// <summary>Of the HTML, after which no further block is added: several times what the largest card has room for.</summary>
    public const int MostCharacters = 20_000;

    [GeneratedRegex("^<h([1-6])[ >]")]
    private static partial Regex Heading();

    [GeneratedRegex("""\bid="([^"]*)" """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Id();

    /// <param name="section">The name of the section, or "" for none. One that isn't there shows the file from its start.</param>
    public static IReadOnlyList<string> Of(RenderedMarkdown rendered, string section)
    {
        if (rendered.FieldValues.TryGetValue(section, out List<string>? values))
            return AsManyAsFit(values);

        IReadOnlyList<string> blocks = rendered.Blocks;
        int start = section == "" ? -1 : blocks.TakeWhile(block => !HasId(block, MarkdownAttributes.IdPrefix + section)).Count();
        // (Only a heading has something that ends: anything else that has the name is where the card starts)
        int level = start >= 0 && start < blocks.Count ? LevelOf(blocks[start]) : 0;
        if (start < 0 || start >= blocks.Count)
            start = 0;

        return AsManyAsFit(blocks.Skip(start).TakeWhile((block, i) => i == 0 || level == 0 || !(LevelOf(block) is > 0 and int next && next <= level)));
    }

    private static List<string> AsManyAsFit(IEnumerable<string> blocks)
    {
        List<string> shown = [];
        int characters = 0;
        foreach (string block in blocks)
        {
            if (characters >= MostCharacters)
                break;
            shown.Add(block);
            characters += block.Length;
        }
        return shown;
    }

    private static bool HasId(string block, string id)
        => Id().Matches(block).Any(match => WebUtility.HtmlDecode(match.Groups[1].Value) == id);

    /// <summary>The level of the heading that the block is, or 0 for any other block.</summary>
    private static int LevelOf(string block) => Heading().Match(block) is { Success: true } heading ? heading.Groups[1].Value[0] - '0' : 0;
}
