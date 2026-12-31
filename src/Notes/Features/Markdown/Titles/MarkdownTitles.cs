using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.Titles;

/// <summary>The title of a markdown file.</summary>
/// <param name="Text">As it is shown, without its markup.</param>
/// <param name="Written">The Markdown of it, which may have references, or null for one that isn't on a single line.</param>
public sealed record MarkdownTitle(string Text, string? Written);

/// <summary>
/// The name a markdown file is shown with in place of its file name: the text of its first top-level heading (<c># Title</c>). Only for showing:
/// addresses, sorting and renaming keep the file name.
/// </summary>
public static partial class MarkdownTitles
{
    /// <summary>
    /// How much of the start of a file is looked at. The listing reads this much of each markdown file, so it is kept small; the page of a file
    /// looks at the same amount, so that both show the same name.
    /// </summary>
    private const int ReadLength = 16 * 1024;

    /// <summary>Knows fields, so that a heading in the value of one isn't taken for one of the file.</summary>
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().Use<FieldsExtension>().Use<EscapedWords>().Build();

    public static bool IsMarkdown(string name)
        => Path.GetExtension(name).Equals(".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>The title of the markdown text, or null if its start has no top-level heading (or only an empty one), or can't be parsed.</summary>
    public static string? Of(string markdown) => Read(markdown)?.Text;

    /// <summary>The same with how it is written.</summary>
    public static MarkdownTitle? Read(string markdown)
    {
        // Parsed rather than searched for "# ", so that a line in a code block or a "#" without a space isn't taken for a heading. Only
        // headings of the document itself count, not one in a quote or a list.
        string start = markdown.Length > ReadLength ? markdown[..ReadLength] : markdown;
        HeadingBlock? heading;
        try
        {
            heading = Markdig.Markdown.Parse(start, Pipeline).OfType<HeadingBlock>().FirstOrDefault(block => block.Level == 1);
        }
        catch (Exception)
        {
            // Text the parser can't take (nested too deeply, say) has no title: one such file must not keep the app from starting
            return null;
        }
        if (heading?.Inline is null)
            return null;

        string title = PlainText.Of(heading.Inline);
        if (title.Length == 0)
            return null;
        Match written = WrittenHeading().Match(start[heading.Span.Start..Math.Min(heading.Span.End + 1, start.Length)]);
        // (Mostly the same, which then is in memory once)
        return new MarkdownTitle(title, !written.Success ? null : written.Groups[1].Value == title ? title : written.Groups[1].Value);
    }

    /// <summary>A heading on one line, without the <c>#</c> before it and those that may be after it.</summary>
    [GeneratedRegex(@"^#[ \t]+([^\r\n]*?)(?:[ \t]+#+)?[ \t]*$")]
    private static partial Regex WrittenHeading();

    /// <summary>
    /// The title of the markdown file on disk (<see cref="Read"/>), or null if it has none or can't be read (it is then shown by its file
    /// name, as any other file).
    /// </summary>
    public static MarkdownTitle? OfFile(string physicalPath)
    {
        try
        {
            using FileStream stream = new(physicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] buffer = new byte[ReadLength];
            int length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            // Not text: nothing in it is a heading
            if (buffer.AsSpan(0, length).Contains((byte)0))
                return null;
            using StreamReader reader = new(new MemoryStream(buffer, 0, length), detectEncodingFromByteOrderMarks: true);
            return Read(reader.ReadToEnd());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
