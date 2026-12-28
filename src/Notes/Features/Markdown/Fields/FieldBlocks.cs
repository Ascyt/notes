using Markdig.Parsers;
using Markdig.Syntax;
using Notes.Features.Lists.Fields;

namespace Notes.Features.Markdown.Fields;

/// <summary>One value of a field: a paragraph without the element of one, or any blocks if it is a longer one. Nothing for an empty field.</summary>
internal sealed class FieldBlock(BlockParser parser, WrittenField written) : ContainerBlock(parser)
{
    public WrittenField Written => written;

    /// <summary>The same for all fields of one name, whose case doesn't matter.</summary>
    public string Key { get; } = written.Name.ToLowerInvariant();

    /// <summary>The name of the section that all values of the field are (<see cref="Rendering.MarkdownSections.MakeNamesUnique"/>).</summary>
    public string? SectionName { get; set; }

    public bool HasValue => Count > 0;

    /// <summary>What the list says about the field that the file is an item of; null outside of one, and where the list has no such field.</summary>
    public ListField? InList { get; set; }

    /// <summary>What the value is by <see cref="InList"/>; Markdown outside of a list, and where it was put in.</summary>
    public ValueDisplay Display { get; set; } = ValueDisplay.Markdown;

    /// <summary>Where the value is in the HTML that was written with it (<see cref="FieldsRenderer"/>).</summary>
    public Range? InHtml { get; set; }
}

/// <summary>Fields that directly follow each other, which are shown together.</summary>
internal sealed class FieldsBlock() : ContainerBlock(null)
{
    /// <summary>
    /// Puts those that follow each other into one. (An empty line between them keeps them apart, as it does with the items of a list.)
    /// </summary>
    /// <param name="container">The text, or a value that is a file put in place, which has fields of its own.</param>
    public static void Group(ContainerBlock container)
    {
        if (!container.Any(block => block is FieldBlock))
            return;
        // (All at once: taking them out one by one would move the rest of the blocks on for each)
        Block[] blocks = [.. container];
        container.Clear();
        FieldsBlock? group = null;
        foreach (Block block in blocks)
        {
            if (block is not FieldBlock field)
            {
                group = null;
                container.Add(block);
                continue;
            }
            if (group?.LastChild is not FieldBlock before || before.Written.LastLine + 1 != field.Written.FirstLine)
            {
                group = new FieldsBlock { Span = field.Span, Line = field.Line, IsOpen = false };
                container.Add(group);
            }
            group.Add(field);
            group.Span.End = field.Span.End;
            if (field.Written.IsPutIn)
                Group(field);
        }
    }
}
