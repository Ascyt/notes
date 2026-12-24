using System.Net;
using System.Text;

namespace Notes.Features.Markdown.CommonMark;

/// <summary>Text written so that it stays text in Markdown, or in an attribute of its HTML.</summary>
internal static class MarkdownEscapes
{
    /// <summary>With a backslash before what would mean something in the middle of a line, and before nothing else, to stay readable.</summary>
    /// <param name="isInTable">Whether it is in a cell of a table, which a "|" would end.</param>
    public static string Text(string text, bool isInTable)
    {
        StringBuilder escaped = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char next = i + 1 < text.Length ? text[i + 1] : ' ';
            bool meansSomething = text[i] switch
            {
                '\\' or '`' or '*' or '[' or ']' or '~' or '<' => true,
                '_' => i == 0 || !char.IsLetterOrDigit(text[i - 1]) || !char.IsLetterOrDigit(next),
                '&' => next == '#' || char.IsAsciiLetter(next),
                '|' => isInTable,
                _ => false
            };
            if (meansSomething)
                _ = escaped.Append('\\');
            _ = escaped.Append(text[i] is '\r' or '\n' ? ' ' : text[i]);
        }
        return escaped.ToString();
    }

    /// <summary>For the value of an attribute, in one line. A "|" would end the cell of a table, also there.</summary>
    public static string Attribute(string value)
        => WebUtility.HtmlEncode(value).ReplaceLineEndings(" ").Replace("|", "&#124;", StringComparison.Ordinal);

    /// <summary>Whether the "&lt;" at the place may start HTML (which is text here), and no backslash before it makes it text already.</summary>
    public static bool StartsHtml(string text, int position)
    {
        if (position + 1 >= text.Length || !(char.IsAsciiLetter(text[position + 1]) || text[position + 1] is '/' or '!' or '?'))
            return false;
        int backslashes = 0;
        while (position - backslashes > 0 && text[position - backslashes - 1] == '\\')
            backslashes++;
        return backslashes % 2 == 0;
    }
}
