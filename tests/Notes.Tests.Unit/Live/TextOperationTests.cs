using System.Text.Json;
using Notes.Features.Editor.Live;

namespace Notes.Tests.Unit.Live;

/// <summary>The changes that the pages editing a file live send, and how two made at the same time are merged.</summary>
public sealed class TextOperationTests
{
    [Fact]
    public void A_change_applies_its_steps()
    {
        TextOperation operation = new TextOperation().Retain(6).Delete(5).Insert("there");

        Assert.Equal("hello there", operation.Apply("hello world"));
    }

    [Theory]
    // "hello world" → "hello there": a place before the change stays, one in what was deleted ends after what was inserted there, as does one
    // at its end
    [InlineData(2, 2)]
    [InlineData(8, 11)]
    [InlineData(11, 11)]
    public void A_place_moves_with_the_text_around_it(int place, int moved)
        => Assert.Equal(moved, new TextOperation().Retain(6).Delete(5).Insert("there").TransformIndex(place));

    [Fact]
    public void A_change_of_another_length_of_text_is_refused()
        => Assert.Throws<ArgumentException>(() => new TextOperation().Retain(3).Apply("four"));

    [Fact]
    public void Two_inserts_at_the_same_place_keep_the_first_ones_text_first()
    {
        TextOperation first = new TextOperation().Retain(2).Insert("A").Retain(2);
        TextOperation second = new TextOperation().Retain(2).Insert("B").Retain(2);

        (TextOperation firstAfter, TextOperation secondAfter) = TextOperation.Transform(first, second);

        Assert.Equal("abABcd", firstAfter.Apply(second.Apply("abcd")));
        Assert.Equal("abABcd", secondAfter.Apply(first.Apply("abcd")));
    }

    [Fact]
    public void Random_changes_made_at_the_same_time_end_in_the_same_text_in_both_orders()
    {
        Random random = new(42);
        for (int i = 0; i < 2000; i++)
        {
            string text = RandomText(random, random.Next(0, 20));
            TextOperation a = RandomChange(random, text);
            TextOperation b = RandomChange(random, text);

            (TextOperation aAfterB, TextOperation bAfterA) = TextOperation.Transform(a, b);

            Assert.Equal(aAfterB.Apply(b.Apply(text)), bAfterA.Apply(a.Apply(text)));
        }
    }

    [Fact]
    public void The_steps_go_to_the_page_and_back_as_ot_js_writes_them()
    {
        TextOperation operation = new TextOperation().Retain(2).Insert("x").Delete(3).Retain(1);

        string json = JsonSerializer.Serialize(operation.ToJson());
        TextOperation? back = TextOperation.FromJson(JsonDocument.Parse(json).RootElement);

        Assert.Equal("[2,\"x\",-3,1]", json);
        Assert.Equal("abxf", back!.Apply("abcdef"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[1.5]")]
    [InlineData("[0]")]
    [InlineData("[true]")]
    [InlineData("[-2147483648]")]
    public void Steps_that_are_no_change_are_refused(string json)
        => Assert.Null(TextOperation.FromJson(JsonDocument.Parse(json).RootElement));

    [Theory]
    [InlineData("a😀b", "a😀c")]
    [InlineData("a😀b", "a😁b")]
    [InlineData("", "new")]
    [InlineData("same", "same")]
    public void The_change_between_two_texts_makes_the_second_and_cuts_no_character(string from, string to)
    {
        TextOperation operation = TextOperation.Between(from, to);

        Assert.Equal(to, operation.Apply(from));
        Assert.True(operation.KeepsCharactersWhole(from));
    }

    [Fact]
    public void A_change_that_cuts_a_character_in_two_is_found()
    {
        // 😀 is two UTF-16 units: deleting only the second one leaves half of it
        TextOperation cut = new TextOperation().Retain(2).Delete(1);
        TextOperation halfInserted = new TextOperation().Insert("\ud83d");

        Assert.False(cut.KeepsCharactersWhole("a😀"));
        Assert.False(halfInserted.KeepsCharactersWhole(""));
    }

    [Fact]
    public void The_text_by_line_ends_like_the_whole_text_and_says_when_lines_were_added_or_removed()
    {
        Random random = new(7);
        for (int i = 0; i < 3000; i++)
        {
            string text = RandomText(random, random.Next(0, 30));
            TextOperation change = RandomChange(random, text);
            string expected = change.Apply(text);
            LiveText lines = new(text);

            bool inPlace = lines.TryApplyWithinLines(change);

            Assert.Equal(inPlace, expected.Count(c => c == '\n') == text.Count(c => c == '\n'));
            if (!inPlace)
            {
                // Nothing changed: it is made anew instead
                Assert.Equal(text, lines.ToString());
                lines.Reset(expected);
            }
            Assert.Equal(expected, lines.ToString());
            Assert.Equal(expected.Length, lines.Length);
            Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(expected), lines.Utf8Bytes);
            for (int at = 0; at < expected.Length; at++)
                Assert.Equal(expected[at], lines.CharAt(at));
        }
    }

    // Some line breaks among the letters, for the text by line
    private static string RandomText(Random random, int length)
        => new([.. Enumerable.Range(0, length).Select(_ => random.Next(0, 6) == 0 ? '\n' : (char)('a' + random.Next(0, 5)))]);

    private static TextOperation RandomChange(Random random, string text)
    {
        TextOperation operation = new();
        int at = 0;
        while (at < text.Length)
        {
            int count = random.Next(1, text.Length - at + 1);
            switch (random.Next(3))
            {
                case 0:
                    _ = operation.Retain(count);
                    break;
                case 1:
                    _ = operation.Delete(count);
                    break;
                default:
                    _ = operation.Insert(RandomText(random, random.Next(1, 4)));
                    continue;
            }
            at += count;
        }
        if (random.Next(2) == 0)
            _ = operation.Insert(RandomText(random, 2));
        return operation;
    }
}
