using Notes.Features.Markdown;
using Notes.Features.Markdown.Preview.Live;

namespace Notes.Tests.Unit.Live;

/// <summary>The blocks of the preview, and what the live preview sends when they change (PreviewChange): only the blocks that did.</summary>
public sealed class PreviewChangeTests
{
    private static IReadOnlyList<string> Blocks(string markdown) => MarkdownRenderer.Render(markdown, "notes.example").Blocks;

    [Fact]
    public void The_blocks_together_are_the_whole_preview()
    {
        const string markdown = "# Title\n\nText[^1]\n\n[link]: https://example.com\n\n- a\n- b\n\n```mermaid\ngraph TD\n```\n\n[^1]: A note.";
        RenderedMarkdown rendered = MarkdownRenderer.Render(markdown, "notes.example");

        Assert.Equal(rendered.Html, string.Concat(rendered.Blocks));
        // (The definition of the link shows nothing, and is no block)
        Assert.Equal(5, rendered.Blocks.Count);
    }

    [Fact]
    public void The_same_text_is_no_change()
        => Assert.Null(PreviewChange.Between(Blocks("one\n\ntwo"), Blocks("one\n\ntwo")));

    [Fact]
    public void Only_the_block_that_changed_is_sent()
    {
        PreviewChange change = PreviewChange.Between(Blocks("one\n\ntwo\n\nthree"), Blocks("one\n\ntwo!\n\nthree"))!;

        Assert.Equal(1, change.From);
        Assert.Equal(1, change.Remove);
        Assert.Contains("two!", Assert.Single(change.Insert));
        Assert.Equal(0, change.Shift);
    }

    [Fact]
    public void Blocks_after_added_lines_are_kept_and_moved()
    {
        PreviewChange change = PreviewChange.Between(Blocks("one\n\ntwo\n\nthree"), Blocks("zero\n\none\n\ntwo\n\nthree"))!;

        Assert.Equal(0, change.From);
        Assert.Equal(0, change.Remove);
        Assert.Contains("zero", Assert.Single(change.Insert));
        Assert.Equal(2, change.Shift);
    }

    [Fact]
    public void A_line_break_within_a_block_moves_the_ones_after_it()
    {
        PreviewChange change = PreviewChange.Between(Blocks("one\n\ntwo\n\nthree"), Blocks("one\nmore\n\ntwo\n\nthree"))!;

        Assert.Equal(0, change.From);
        Assert.Equal(1, change.Remove);
        Assert.Single(change.Insert);
        Assert.Equal(1, change.Shift);
    }

    [Fact]
    public void Blocks_that_moved_by_different_lines_are_sent_again()
    {
        // A blank line more between the last two: "three" moves by one more line than "two" does
        PreviewChange change = PreviewChange.Between(Blocks("one\n\ntwo\n\nthree"), Blocks("one\n\ntwo\n\n\nthree"))!;

        Assert.Equal(2, change.From);
        Assert.Equal(0, change.Remove);
        Assert.Empty(change.Insert);
        Assert.Equal(1, change.Shift);
    }

    [Fact]
    public void Removed_blocks_are_removed()
    {
        PreviewChange change = PreviewChange.Between(Blocks("one\n\ntwo\n\nthree"), Blocks("one"))!;

        Assert.Equal(1, change.From);
        Assert.Equal(2, change.Remove);
        Assert.Empty(change.Insert);
    }
}
