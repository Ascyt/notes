using System.Diagnostics;
using Notes.Features.Information;

namespace Notes.Tests.Unit.Information;

[Collection(nameof(TimedTests))]
public sealed class TextCountsTests
{
    [Theory]
    [InlineData("", 1, 0, 0)]
    [InlineData("one", 1, 1, 3)]
    [InlineData("one two\r\nthree\n", 3, 3, 14)]
    [InlineData("- it's a well-known dash – 42 %", 1, 5, 31)]
    [InlineData("e\u0301 👨‍👩‍👧", 1, 2, 3)]
    public void Lines_words_and_characters_are_counted_as_a_reader_sees_them(string text, int lines, int words, int characters)
        => Assert.Equal(new TextCounts(lines, words, characters), TextCounts.Of(text));

    [Fact]
    public void Reading_time_counts_the_words_that_are_shown()
    {
        static string Words(int count) => string.Concat(Enumerable.Repeat("<p>wo<strong>r</strong>d</p>", count));

        Assert.Null(TextCounts.ReadingMinutesOf("<p class=\"many words in here\"> &nbsp; </p>"));
        Assert.Equal(1, TextCounts.ReadingMinutesOf(Words(1)));
        Assert.Equal(1, TextCounts.ReadingMinutesOf(Words(299)));
        Assert.Equal(2, TextCounts.ReadingMinutesOf(Words(300)));
        Assert.Equal(5, TextCounts.ReadingMinutesOf(Words(1000)));
    }

    [Theory]
    [InlineData("<a ")]
    [InlineData("<")]
    [InlineData("e\u0301")]
    public void No_text_takes_long(string repeated)
    {
        string text = string.Concat(Enumerable.Repeat(repeated, 2_000_000));
        Stopwatch watch = Stopwatch.StartNew();
        _ = TextCounts.Of(text);
        _ = TextCounts.ReadingMinutesOf(text);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed}");
    }
}
