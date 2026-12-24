using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Notes.Features.Information;

/// <summary>How much is in a text.</summary>
/// <param name="Lines">As many as the editor numbers.</param>
/// <param name="Characters">What a reader takes for one: a letter with its accents, an emoji made of several, a line break.</param>
public sealed partial record TextCounts(int Lines, int Words, int Characters)
{
    private const int WordsPerMinute = 200;

    public static TextCounts Of(string text)
    {
        int characters = 0;
        for (int at = 0; at < text.Length; at += StringInfo.GetNextTextElementLength(text, at))
            characters++;
        return new TextCounts(text.AsSpan().Count('\n') + 1, WordsIn(text), characters);
    }

    /// <summary>What is between spaces and has a letter or digit in it, so that a dash or the mark of a list is none.</summary>
    public static int WordsIn(string text)
    {
        int words = 0;
        bool isInWord = false;
        foreach (char character in text)
        {
            if (char.IsWhiteSpace(character))
                isInWord = false;
            // (Half of a character outside the basic plane counts as a letter: most of those in words are)
            else if (!isInWord && (char.IsLetterOrDigit(character) || char.IsHighSurrogate(character)))
            {
                isInWord = true;
                words++;
            }
        }
        return words;
    }

    /// <summary>About how many minutes it takes to read a rendered text, by the words that are shown; null if it has none.</summary>
    public static int? ReadingMinutesOf(string html)
    {
        // Markup within a word doesn't end it (<strong>wo</strong>rd), that of a paragraph or a cell does
        string text = OtherTag().Replace(TagInText().Replace(html, ""), " ");
        int words = WordsIn(WebUtility.HtmlDecode(text));
        return words == 0 ? null : Math.Max(1, (int)Math.Round((double)words / WordsPerMinute, MidpointRounding.AwayFromZero));
    }

    [GeneratedRegex("</?(?:a|abbr|b|cite|code|del|em|i|ins|mark|s|small|span|strong|sub|sup|u)(?:\\s[^>]*)?>", RegexOptions.NonBacktracking)]
    private static partial Regex TagInText();

    [GeneratedRegex("<[^>]*>", RegexOptions.NonBacktracking)]
    private static partial Regex OtherTag();
}
