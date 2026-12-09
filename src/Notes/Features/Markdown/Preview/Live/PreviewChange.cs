using System.Globalization;
using System.Text.RegularExpressions;

namespace Notes.Features.Markdown.Preview.Live;

/// <summary>
/// What changed between two renderings of a markdown file, as the live preview sends it (markdown-live.ts): the blocks from
/// <see cref="From"/> on, <see cref="Remove"/> of them, make way for <see cref="Insert"/>; the blocks after them stay, and their lines
/// (<c>data-source-line</c>) move by <see cref="Shift"/>.
/// </summary>
public sealed partial record PreviewChange(int From, int Remove, IReadOnlyList<string> Insert, int Shift)
{
    /// <summary>
    /// The change from the blocks the page has to the new ones, or null if they are the same. Blocks that only moved to other lines (lines were
    /// added above them) count as the same, so typing near the top doesn't send the whole text again.
    /// </summary>
    public static PreviewChange? Between(IReadOnlyList<string> old, IReadOnlyList<string> current)
    {
        // The same from the start
        int from = 0;
        while (from < old.Count && from < current.Count && old[from] == current[from])
            from++;

        // The same from the end, moved by the same number of lines (a block whose lines aren't known moves along with any)
        int kept = 0;
        int? shift = null;
        while (kept < old.Count - from && kept < current.Count - from)
        {
            PlacedBlock before = PlacedBlock.Of(old[old.Count - 1 - kept]);
            PlacedBlock after = PlacedBlock.Of(current[current.Count - 1 - kept]);
            if (before.Html != after.Html)
                break;
            if (before.Line is { } oldLine && after.Line is { } newLine)
            {
                if (shift is { } known && known != newLine - oldLine)
                    break;
                shift = newLine - oldLine;
            }
            kept++;
        }

        int remove = old.Count - from - kept;
        List<string> insert = [.. current.Skip(from).Take(current.Count - from - kept)];
        return remove == 0 && insert.Count == 0 && (shift ?? 0) == 0 ? null : new PreviewChange(from, remove, insert, shift ?? 0);
    }

    /// <summary>A block with its lines counted from its first one, and that line (null if it says none).</summary>
    private sealed partial record PlacedBlock(string Html, int? Line)
    {
        [GeneratedRegex("data-source-line=\"(\\d+)\"")]
        private static partial Regex LineAttribute();

        public static PlacedBlock Of(string html)
        {
            // The first line it names is where it starts: the block's own element comes before what it contains
            Match first = LineAttribute().Match(html);
            if (!first.Success)
                return new PlacedBlock(html, null);
            int start = int.Parse(first.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
            string relative = LineAttribute().Replace(html, match =>
                $"data-source-line=\"{int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) - start}\"");
            return new PlacedBlock(relative, start);
        }
    }
}
