using Notes.Features.Markdown.Fields;

namespace Notes.Tests.Unit.Lists;

/// <summary>What is kept in memory of the fields of an item (<see cref="FieldValue"/>).</summary>
public sealed class FieldValueTests
{
    [Fact]
    public void All_fields_are_kept_in_order_with_their_lines_and_without_the_space_around_them()
        => Assert.Equal(
            [new("born", "1990", false, 3, false), new("phone", "", false, 4, false), new("about", "One\n\nTwo", true, 6, false)],
            FieldValue.AllIn("# John\n\nborn::   1990  \nphone::\n\nabout::\n\nOne\n\nTwo\n\n::\n"));

    [Fact]
    public void Of_a_very_long_value_the_start_is_kept_up_to_the_end_of_a_word()
    {
        FieldValue value = Assert.Single(FieldValue.AllIn("about:: " + string.Concat(Enumerable.Repeat("word ", 1000))));
        Assert.True(value.IsCut);
        Assert.InRange(value.Text.Length, FieldValue.MostKept - 10, FieldValue.MostKept);
        Assert.EndsWith(" word", value.Text);
    }

    [Fact]
    public void A_character_of_two_halves_is_never_cut_apart()
    {
        FieldValue value = Assert.Single(FieldValue.AllIn("a:: x" + string.Concat(Enumerable.Repeat("😀", 1000))));
        Assert.False(char.IsHighSurrogate(value.Text[^1]));
        Assert.True(value.IsCut);
    }
}
